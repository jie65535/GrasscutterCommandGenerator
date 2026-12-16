// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GrasscutterTools.Modern
{
    // Framework 4.8's SslStream has no ALPN API. Use Schannel for TLS and the Windows
    // SSL policy for server authentication. One stream owns one connection and its socket.
    internal sealed class ShenTlsStream : Stream
    {
        private readonly Stream wire;
        private readonly Session session = new();
        private readonly SemaphoreSlim reader = new(1, 1), writer = new(1, 1);
        private readonly byte[] incoming = new byte[64 * 1024];
        private readonly byte[] outgoing, plaintext;
        private int received, plainOffset, plainCount;
        private bool end;
        private int closed;

        internal ShenTlsStream(Stream wire, string host, string caFile)
        {
            this.wire = wire ?? throw new ArgumentNullException(nameof(wire));
            try
            {
                if (string.IsNullOrWhiteSpace(host) || host.IndexOf('\0') >= 0)
                    throw new ArgumentException(nameof(host));
                session.Acquire();
                // The caller connects and registers cancellation on the socket before entering here.
                // Keep unconsumed bytes: the last server flight can include HTTP/2 SETTINGS.
                while (!session.Handshake(host, incoming, ref received, wire))
                {
                    int next = wire.Read(incoming, received, Remaining());
                    if (next == 0) throw new EndOfStreamException("TLS handshake");
                    received += next;
                }
                session.Authenticate(host, caFile);
                outgoing = new byte[session.RecordSize];
                plaintext = new byte[session.MaxMessage];
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private int Remaining() => received < incoming.Length ? incoming.Length - received :
            throw new IOException("TLS record too large");

        private void CheckOpen()
        {
            if (Volatile.Read(ref closed) != 0) throw new ObjectDisposedException(nameof(ShenTlsStream));
        }

        private static void Validate(byte[] buffer, int offset, int count)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            if (offset < 0 || offset > buffer.Length) throw new ArgumentOutOfRangeException(nameof(offset));
            if (count < 0 || count > buffer.Length - offset) throw new ArgumentOutOfRangeException(nameof(count));
        }

        // NetworkStream on .NET Framework cannot cancel a pending socket read. Cancellation
        // of an active operation aborts this short-lived RPC, including its other direction.
        private CancellationTokenRegistration AbortOnCancel(CancellationToken token) =>
            token.Register(state => ((ShenTlsStream)state).Dispose(), this);

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Validate(buffer, offset, count);
            CheckOpen();
            if (count == 0) return 0;
            await reader.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var cancel = AbortOnCancel(cancellationToken);
                CheckOpen();
                while (plainCount == 0 && !end)
                {
                    if (received != 0)
                    {
                        lock (session)
                        {
                            CheckOpen();
                            plainOffset = 0;
                            if (session.Decrypt(incoming, ref received, plaintext, out plainCount, out end))
                                continue;
                        }
                    }
                    int next = await wire.ReadAsync(incoming, received, Remaining(), cancellationToken).ConfigureAwait(false);
                    if (next == 0)
                    {
                        if (received != 0) throw new EndOfStreamException("Incomplete TLS record");
                        end = true;
                    }
                    received += next;
                }
                cancellationToken.ThrowIfCancellationRequested();
                count = Math.Min(count, plainCount);
                Buffer.BlockCopy(plaintext, plainOffset, buffer, offset, count);
                plainOffset += count;
                plainCount -= count;
                return count;
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            finally { reader.Release(); }
        }

        public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Validate(buffer, offset, count);
            CheckOpen();
            if (count == 0) return;
            await writer.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var cancel = AbortOnCancel(cancellationToken);
                while (count > 0)
                {
                    int take = Math.Min(count, session.MaxMessage);
                    int length;
                    lock (session)
                    {
                        CheckOpen();
                        length = session.Encrypt(buffer, offset, take, outgoing);
                    }
                    await wire.WriteAsync(outgoing, 0, length, cancellationToken).ConfigureAwait(false);
                    offset += take;
                    count -= take;
                }
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            finally { writer.Release(); }
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
        public override void Write(byte[] buffer, int offset, int count) =>
            WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
        public override void Flush() { CheckOpen(); wire.Flush(); }
        public override bool CanRead => Volatile.Read(ref closed) == 0;
        public override bool CanWrite => CanRead;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref closed, 1) == 0)
            {
                try { wire.Dispose(); }
                finally { lock (session) session.Dispose(); }
            }
            base.Dispose(disposing);
        }

        // SSPI pointers are scoped to synchronous calls. After construction the owner serializes
        // these calls with Release, and never holds the lock over an asynchronous socket operation.
        private sealed unsafe class Session : IDisposable
        {
            private const int Continue = 0x90312, Expired = 0x90317, Renegotiate = 0x90321;
            private const int Incomplete = unchecked((int)0x80090318);
            private const int StreamSizes = 4, ApplicationProtocol = 35, RemoteCertificate = 0x53, ConnectionInfo = 0x5a;
            private const int Negotiated = 1, Alpn = 2, Tls12 = 0x800, Tls13 = 0x2000;
            private const uint ManualValidation = 0x08, NoDefaultCredentials = 0x10, StrongCrypto = 0x400000;
            private const uint ClientFlags = ManualValidation | NoDefaultCredentials | StrongCrypto;
            private const string Provider = "Microsoft Unified Security Protocol Provider";
            private const int Outbound = 2, NativeData = 0x10;
            private const int ReplayDetect = 4, SequenceDetect = 8, Confidentiality = 16, AllocateMemory = 0x100;
            private const int StreamMode = 0x8000, ManualAuth = 0x80000;
            private const int Requirements = ReplayDetect | SequenceDetect | Confidentiality | AllocateMemory | StreamMode | ManualAuth;
            // SEC_APPLICATION_PROTOCOLS: 9-byte ALPN list, 3-byte wire protocol list, "h2".
            private static readonly byte[] Protocols = { 9, 0, 0, 0, Alpn, 0, 0, 0, 3, 0, 2, (byte)'h', (byte)'2' };

            private SecurityHandle credentials, context;
            private Sizes sizes;
            private bool first = true, tls13;
            internal int MaxMessage => sizes.Message;
            internal int RecordSize => sizes.Header + sizes.Message + sizes.Trailer;

            private static void Check(int status, string action)
            {
                if (status != 0) throw new AuthenticationException($"Schannel {action} (0x{status:X8})", new Win32Exception(status));
            }

            internal void Acquire()
            {
                const uint Ssl2 = 8, Ssl3 = 0x20, Tls10 = 0x80, Tls11 = 0x200;
                var parameters = new TlsParameters { Disabled = Ssl2 | Ssl3 | Tls10 | Tls11 };
                var modern = new Credentials { Version = 5, Flags = ClientFlags, ParameterCount = 1, Parameters = &parameters };
                int status = AcquireCredentialsHandleW(null, Provider, Outbound, null, &modern, null, null, out credentials, out _);
                if (status == 0) return;
                // SCH_CREDENTIALS requires Windows 10 1809. Older systems use TLS 1.2 explicitly.
                var legacy = new LegacyCredentials { Version = 4, Flags = ClientFlags, Protocols = Tls12 };
                Check(AcquireCredentialsHandleW(null, Provider, Outbound, null, &legacy, null, null, out credentials, out _), "credentials");
            }

            private static void Keep(byte[] data, ref int count, int extra)
            {
                if ((uint)extra > (uint)count) throw new IOException("Invalid TLS input length");
                if (extra > 0) Buffer.BlockCopy(data, count - extra, data, 0, extra);
                count = extra;
            }

            internal bool Handshake(string host, byte[] data, ref int count, Stream wire)
            {
                do
                {
                    int status = Step(host, data, ref count, wire);
                    if (status == 0) return true;
                    if (status == Incomplete) return false;
                    if (status != Continue) Check(status, "handshake");
                }
                while (count > 0);
                return false;
            }

            private int Step(string host, byte[] data, ref int count, Stream wire)
            {
                BufferDescriptor* inputs = stackalloc BufferDescriptor[2];
                BufferDescriptor output = new(BufferType.Token, null, 0);
                fixed (byte* protocols = Protocols, input = data)
                fixed (SecurityHandle* current = &context)
                {
                    inputs[0] = first ? new(BufferType.Protocols, protocols, Protocols.Length) : new(BufferType.Token, input, count);
                    inputs[1] = default;
                    var src = new Descriptor(inputs, first ? 1 : 2);
                    var dst = new Descriptor(&output, 1);
                    try
                    {
                        int status = InitializeSecurityContextW(ref credentials, first ? null : current, host, Requirements,
                            0, NativeData, &src, 0, current, &dst, out _, out _);
                        first = false;
                        if (output.Length != 0)
                        {
                            if (wire == null) throw new AuthenticationException("Unexpected TLS renegotiation");
                            var token = new byte[output.Length];
                            Marshal.Copy((IntPtr)output.Data, token, 0, token.Length);
                            wire.Write(token, 0, token.Length);
                        }
                        if (status != Incomplete) Keep(data, ref count, inputs[1].Type == BufferType.Extra ? inputs[1].Length : 0);
                        return status;
                    }
                    finally { if (output.Data != null) FreeContextBuffer(output.Data); }
                }
            }

            internal void Authenticate(string host, string caFile)
            {
                Negotiation protocol = default;
                Check(QueryContextAttributesW(ref context, ApplicationProtocol, &protocol), "ALPN");
                if (protocol.Status != Negotiated || protocol.Extension != Alpn || protocol.Length != 2 ||
                    protocol.Id[0] != 'h' || protocol.Id[1] != '2')
                    throw new AuthenticationException("HTTP/2 ALPN (h2)");
                Connection connection = default;
                Check(QueryContextAttributesW(ref context, ConnectionInfo, &connection), "protocol");
                if (connection.Protocol != Tls12 && connection.Protocol != Tls13)
                    throw new AuthenticationException("TLS 1.2+");
                tls13 = connection.Protocol == Tls13;
                IntPtr cert = IntPtr.Zero;
                Check(QueryContextAttributesW(ref context, RemoteCertificate, &cert), "server certificate");
                try { ServerTrust.Verify(cert, host, caFile); }
                finally { ServerTrust.CertFreeCertificateContext(cert); }

                fixed (Sizes* info = &sizes)
                    Check(QueryContextAttributesW(ref context, StreamSizes, info), "record size");
                if (sizes.Message <= 0 || sizes.Message > 65536 || sizes.Header < 0 || sizes.Trailer < 0 ||
                    (long)sizes.Message + sizes.Header + sizes.Trailer > 65536)
                    throw new AuthenticationException("Invalid TLS record size");
            }

            internal bool Decrypt(byte[] input, ref int count, byte[] plain, out int length, out bool end)
            {
                length = 0;
                end = false;
                BufferDescriptor* buffers = stackalloc BufferDescriptor[4];
                fixed (byte* p = input)
                {
                    buffers[0] = new(BufferType.Data, p, count);
                    buffers[1] = buffers[2] = buffers[3] = default;
                    var record = new Descriptor(buffers, 4);
                    int status = DecryptMessage(ref context, ref record, 0, out _);
                    if (status == Incomplete) return false;
                    if (status == Expired) { end = true; return true; }
                    if (status != Renegotiate || !tls13) Check(status, "decrypt");
                    int extra = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        var part = buffers[i];
                        if (part.Type == BufferType.Extra) extra = part.Length;
                        if (part.Type != BufferType.Data || part.Length == 0) continue;
                        if ((uint)part.Length > (uint)(plain.Length - length) || part.Data < p || part.Data + part.Length > p + count)
                            throw new IOException("Invalid TLS record");
                        Marshal.Copy((IntPtr)part.Data, plain, length, part.Length);
                        length += part.Length;
                    }
                    Keep(input, ref count, extra);
                    // Schannel reports TLS 1.3 session tickets as SEC_I_RENEGOTIATE. Consume
                    // the ticket without allowing a second handshake on this HTTP/2 connection.
                    if (status == Renegotiate) Check(Step(null, input, ref count, null), "TLS 1.3 session ticket");
                    return true;
                }
            }

            internal int Encrypt(byte[] data, int offset, int length, byte[] record)
            {
                Buffer.BlockCopy(data, offset, record, sizes.Header, length);
                BufferDescriptor* buffers = stackalloc BufferDescriptor[4];
                fixed (byte* p = record)
                {
                    buffers[0] = new(BufferType.Header, p, sizes.Header);
                    buffers[1] = new(BufferType.Data, p + sizes.Header, length);
                    buffers[2] = new(BufferType.Trailer, p + sizes.Header + length, sizes.Trailer);
                    buffers[3] = default;
                    var message = new Descriptor(buffers, 4);
                    Check(EncryptMessage(ref context, 0, ref message, 0), "encrypt");
                    return checked(buffers[0].Length + buffers[1].Length + buffers[2].Length);
                }
            }

            private void Release()
            {
                if (context.Valid) { DeleteSecurityContext(ref context); context = default; }
                if (credentials.Valid) { FreeCredentialsHandle(ref credentials); credentials = default; }
            }
            ~Session() => Release();
            public void Dispose() { Release(); GC.SuppressFinalize(this); }

            // Layouts from sspi.h and schannel.h. Keep all pointers inside this interop boundary.
            private enum BufferType { Data = 1, Token = 2, Extra = 5, Trailer = 6, Header = 7, Protocols = 18 }
            private struct SecurityHandle
            {
                public IntPtr Lower, Upper;
                public bool Valid => Lower != IntPtr.Zero || Upper != IntPtr.Zero;
            }
            private struct TlsParameters
            {
                public uint AlpnCount;
                public IntPtr AlpnIds;
                public uint Disabled, CryptoCount;
                public IntPtr Crypto;
                public uint Flags;
            }
            private struct Credentials
            {
                public uint Version, Format, CertificateCount;
                public IntPtr Certificates, RootStore;
                public uint MapperCount;
                public IntPtr Mappers;
                public uint Lifetime, Flags, ParameterCount;
                public TlsParameters* Parameters;
            }
            private struct LegacyCredentials
            {
                public uint Version, CertificateCount;
                public IntPtr Certificates, RootStore;
                public uint MapperCount;
                public IntPtr Mappers;
                public uint AlgorithmCount;
                public IntPtr Algorithms;
                public uint Protocols, Minimum, Maximum, Lifetime, Flags, Format;
            }
            private struct Sizes { public int Header, Trailer, Message, Buffers, Block; }
            private struct Connection { public int Protocol, Cipher, CipherBits, Hash, HashBits, Exchange, ExchangeBits; }
            private struct Negotiation { public int Status, Extension; public byte Length; public fixed byte Id[255]; }
            private struct BufferDescriptor
            {
                public int Length;
                public BufferType Type;
                public byte* Data;
                public BufferDescriptor(BufferType type, byte* data, int length) { Length = length; Type = type; Data = data; }
            }
            private struct Descriptor
            {
                public int Version, Count;
                public BufferDescriptor* Buffers;
                public Descriptor(BufferDescriptor* buffers, int count) { Version = 0; Count = count; Buffers = buffers; }
            }
            private const string Sspi = "secur32.dll";
            [DllImport(Sspi, ExactSpelling = true, CharSet = CharSet.Unicode)]
            private static extern int AcquireCredentialsHandleW(string principal, string provider, int usage, void* id,
                void* data, void* getKey, void* argument, out SecurityHandle result, out long expiry);
            [DllImport(Sspi, ExactSpelling = true, CharSet = CharSet.Unicode)]
            private static extern int InitializeSecurityContextW(ref SecurityHandle credentials, SecurityHandle* previous, string name,
                int flags, int reserved, int representation, Descriptor* input, int reserved2, SecurityHandle* next,
                Descriptor* output, out int attributes, out long expiry);
            [DllImport(Sspi)] private static extern int DeleteSecurityContext(ref SecurityHandle context);
            [DllImport(Sspi)] private static extern int FreeCredentialsHandle(ref SecurityHandle credentials);
            [DllImport(Sspi)] private static extern int FreeContextBuffer(void* buffer);
            [DllImport(Sspi, ExactSpelling = true)] private static extern int QueryContextAttributesW(ref SecurityHandle context, int attribute, void* result);
            [DllImport(Sspi)] private static extern int EncryptMessage(ref SecurityHandle context, int quality, ref Descriptor message, int sequence);
            [DllImport(Sspi)] private static extern int DecryptMessage(ref SecurityHandle context, ref Descriptor message, int sequence, out int quality);
        }

        private static unsafe class ServerTrust
        {
            private const int X509Encoding = 1, MemoryStore = 2, CreateNewStore = 0x2000, AddAlways = 4;
            private const int SslPolicy = 4, ServerAuthentication = 2;
            private const int CacheOnly = 4, NoRootDownload = 0x100, DisableAia = 0x2000;
            private const int UntrustedRoot = unchecked((int)0x800B0109), IncompleteChain = unchecked((int)0x800B010A);
            private const int AltName = 12, DnsName = 3, IpAddress = 8;
            private const string Begin = "-----BEGIN CERTIFICATE-----", End = "-----END CERTIFICATE-----";

            internal static void Verify(IntPtr context, string host, string caFile)
            {
                using var leaf = new X509Certificate2(context);
                RequireSubjectAltName(leaf, host);
                IntPtr roots = IntPtr.Zero, engine = IntPtr.Zero;
                try
                {
                    if (!string.IsNullOrEmpty(caFile))
                    {
                        roots = CertOpenStore(new IntPtr(MemoryStore), 0, IntPtr.Zero, CreateNewStore, IntPtr.Zero);
                        Require(roots != IntPtr.Zero);
                        ReadRoots(caFile, roots);
                    }
                    // Trust normal Windows roots first. A supplied PEM adds an independent,
                    // in-memory chain engine. Neither policy suppresses *any* certificate error.
                    int error = VerifyChain(context, host, IntPtr.Zero);
                    if (roots != IntPtr.Zero && error is UntrustedRoot or IncompleteChain)
                    {
                        var config = new EngineConfig { Size = sizeof(EngineConfig), ExclusiveRoot = roots };
                        Require(CertCreateCertificateChainEngine(ref config, out engine));
                        error = VerifyChain(context, host, engine);
                    }
                    if (error != 0) throw new AuthenticationException($"TLS certificate (0x{error:X8})", new Win32Exception(error));
                }
                finally
                {
                    if (engine != IntPtr.Zero) CertFreeCertificateChainEngine(engine);
                    if (roots != IntPtr.Zero) CertCloseStore(roots, 0);
                }
            }

            private static void Require(bool success)
            {
                if (!success) throw new AuthenticationException("Windows certificate verification", new Win32Exception(Marshal.GetLastWin32Error()));
            }

            private static void ReadRoots(string path, IntPtr roots)
            {
                using var file = File.OpenRead(path);
                if (file.Length == 0 || file.Length > 1024 * 1024) throw new AuthenticationException("PEM size");
                using var reader = new StreamReader(file, Encoding.UTF8);
                string pem = reader.ReadToEnd().Trim();
                int offset = 0, count = 0;
                while (offset < pem.Length)
                {
                    if (string.CompareOrdinal(pem, offset, Begin, 0, Begin.Length) != 0)
                        throw new AuthenticationException("PEM certificate expected");
                    int start = offset + Begin.Length;
                    int end = pem.IndexOf(End, start, StringComparison.Ordinal);
                    if (end < 0) throw new AuthenticationException("Incomplete PEM");
                    byte[] der;
                    try { der = Convert.FromBase64String(pem.Substring(start, end - start)); }
                    catch (FormatException ex) { throw new AuthenticationException("Invalid PEM certificate", ex); }
                    Require(CertAddEncodedCertificateToStore(roots, X509Encoding, der, der.Length, AddAlways, IntPtr.Zero));
                    count++;
                    offset = end + End.Length;
                    while (offset < pem.Length && char.IsWhiteSpace(pem[offset])) offset++;
                }
                if (count == 0) throw new AuthenticationException("Empty PEM");
            }

            private static int VerifyChain(IntPtr context, string host, IntPtr engine)
            {
                // Include intermediates provided in the Schannel handshake. Chain building must
                // not cause additional outbound connections to certificate-controlled URLs.
                var usage = Encoding.ASCII.GetBytes("1.3.6.1.5.5.7.3.1\0"); // id-kp-serverAuth
                fixed (byte* serverAuth = usage)
                fixed (char* name = host)
                {
                    byte* oid = serverAuth;
                    var options = new ChainParameters
                    {
                        Size = sizeof(ChainParameters),
                        Match = new UsageMatch { Usage = new Usage { Count = 1, Identifiers = &oid } }
                    };
                    var store = ((CertificateContext*)context)->Store;
                    Require(CertGetCertificateChain(engine, context, IntPtr.Zero, store, ref options,
                        CacheOnly | DisableAia | NoRootDownload, IntPtr.Zero, out var chain));
                    try
                    {
                        var ssl = new SslOptions { Size = sizeof(SslOptions), Authentication = ServerAuthentication, Name = name };
                        var policy = new Policy { Size = sizeof(Policy), Options = &ssl };
                        var result = new PolicyStatus { Size = sizeof(PolicyStatus) };
                        Require(CertVerifyCertificateChainPolicy(new IntPtr(SslPolicy), chain, ref policy, ref result));
                        return result.Error;
                    }
                    finally { CertFreeCertificateChain(chain); }
                }
            }

            // Windows checks the DNS name (including wildcards). Require a SAN of the right
            // kind so an absent SAN cannot silently fall back to the subject common name.
            private static void RequireSubjectAltName(X509Certificate2 leaf, string host)
            {
                byte[] encoded = leaf.Extensions["2.5.29.17"]?.RawData ?? throw new AuthenticationException("TLS SAN");
                byte[] address = IPAddress.TryParse(host, out var ip) ? ip.GetAddressBytes() : null;
                int size = 0;
                Require(CryptDecodeObjectEx(X509Encoding, new IntPtr(AltName), encoded, encoded.Length, 0, null, null, ref size));
                var data = new byte[size];
                fixed (byte* storage = data)
                {
                    Require(CryptDecodeObjectEx(X509Encoding, new IntPtr(AltName), encoded, encoded.Length, 0, null, storage, ref size));
                    var names = (Names*)storage;
                    for (int i = 0; i < names->Count; i++)
                    {
                        var entry = names->Entries[i];
                        if (address == null && entry.Type == DnsName) return;
                        if (address == null || entry.Type != IpAddress || entry.Value.Length != address.Length) continue;
                        int j = 0;
                        while (j < address.Length && address[j] == entry.Value.Bytes[j]) j++;
                        if (j == address.Length) return;
                    }
                }
                throw new AuthenticationException("TLS SAN");
            }

            // Wincrypt.h layouts. Unused fields are zero, including all policy exception flags.
            private struct EngineConfig
            {
                public int Size;
                public IntPtr Root, Trust, Other;
                public int Count;
                public IntPtr AdditionalStores;
                public int Flags, Timeout, MaximumCached, CycleModulus;
                public IntPtr ExclusiveRoot, ExclusiveTrustedPeople;
                public int ExclusiveFlags;
            }
            [StructLayout(LayoutKind.Sequential)]
            private struct CertificateContext { public int Encoding; public IntPtr Data; public int Length; public IntPtr Info, Store; }
            private struct Usage { public int Count; public byte** Identifiers; }
            private struct UsageMatch { public int Type; public Usage Usage; }
            private struct ChainParameters { public int Size; public UsageMatch Match; }
            private struct SslOptions { public int Size, Authentication, Checks; public char* Name; }
            private struct Policy { public int Size, Flags; public SslOptions* Options; }
            private struct PolicyStatus { public int Size, Error, ChainIndex, ElementIndex; public IntPtr Extra; }
            [StructLayout(LayoutKind.Sequential)]
            private struct Names { public int Count; public NameEntry* Entries; }
            [StructLayout(LayoutKind.Sequential)]
            private struct NameEntry { public int Type; public Blob Value; }
            [StructLayout(LayoutKind.Sequential)]
            private struct Blob { public int Length; public byte* Bytes; }

            private const string Crypto = "crypt32.dll";
            [DllImport(Crypto)] internal static extern bool CertFreeCertificateContext(IntPtr context);
            [DllImport(Crypto, SetLastError = true)] private static extern IntPtr CertOpenStore(IntPtr provider, int encoding, IntPtr key, int flags, IntPtr parameter);
            [DllImport(Crypto)] private static extern bool CertCloseStore(IntPtr store, int flags);
            [DllImport(Crypto, SetLastError = true)] private static extern bool CertAddEncodedCertificateToStore(IntPtr store, int encoding, byte[] data, int size, int disposition, IntPtr result);
            [DllImport(Crypto, SetLastError = true)] private static extern bool CertCreateCertificateChainEngine(ref EngineConfig config, out IntPtr engine);
            [DllImport(Crypto)] private static extern void CertFreeCertificateChainEngine(IntPtr engine);
            [DllImport(Crypto, SetLastError = true)] private static extern bool CertGetCertificateChain(IntPtr engine, IntPtr certificate, IntPtr time, IntPtr store,
                ref ChainParameters options, int flags, IntPtr reserved, out IntPtr chain);
            [DllImport(Crypto)] private static extern void CertFreeCertificateChain(IntPtr chain);
            [DllImport(Crypto, SetLastError = true)] private static extern bool CertVerifyCertificateChainPolicy(IntPtr code, IntPtr chain, ref Policy policy, ref PolicyStatus status);
            [DllImport(Crypto, SetLastError = true)] private static extern bool CryptDecodeObjectEx(int encoding, IntPtr type, byte[] encoded, int length,
                int flags, void* options, void* result, ref int size);
        }
    }
}
