// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunShenTlsChecks()
        {
            await Task.Run(ShenRuntime.EnsureLoaded);
            await Task.Run(CheckTlsLoopback);
            Console.WriteLine("Open-Shen TLS checks passed");
        }

        // The reference server runs on loopback only. Ephemeral keys never leave memory.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static async Task CheckTlsLoopback()
        {
            static string Pem(string kind, byte[] der) =>
                $"-----BEGIN {kind}-----\n{Convert.ToBase64String(der, Base64FormattingOptions.InsertLineBreaks)}\n-----END {kind}-----\n";
            static CngKey NewKey() => CngKey.Create(CngAlgorithm.ECDsaP256, null,
                new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.AllowPlaintextExport });
            using var rootKey = NewKey();
            using var signer = new ECDsaCng(rootKey);
            var now = DateTimeOffset.UtcNow;
            var authority = new CertificateRequest("CN=Shen test root", signer, HashAlgorithmName.SHA256);
            authority.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            using var root = authority.CreateSelfSigned(now.AddDays(-3), now.AddDays(1));
            using var key = NewKey();
            using var algorithm = new ECDsaCng(key);
            string privateKey = Pem("PRIVATE KEY", key.Export(CngKeyBlobFormat.Pkcs8PrivateBlob));
            var file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid() + ".pem");
            var rootPem = Pem("CERTIFICATE", root.RawData);
            X509Certificate2 Issue(bool self = false, bool expired = false, bool san = true, bool serverAuth = true)
            {
                var request = new CertificateRequest("CN=localhost", algorithm, HashAlgorithmName.SHA256);
                if (san)
                {
                    var names = new SubjectAlternativeNameBuilder();
                    names.AddDnsName("localhost");
                    names.AddIpAddress(IPAddress.Loopback);
                    request.CertificateExtensions.Add(names.Build());
                }
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection
                    { new Oid(serverAuth ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2") }, false));
                return self ? request.CreateSelfSigned(now.AddHours(-1), now.AddHours(1))
                    : request.Create(root, now.AddDays(-2), now.AddHours(expired ? -1 : 1), Guid.NewGuid().ToByteArray());
            }

            async Task WithServer(X509Certificate2 certificate, Func<int, Task> check)
            {
                var pair = new KeyCertificatePair(Pem("CERTIFICATE", certificate.RawData), privateKey);
                var bytes = Marshallers.Create<byte[]>(value => value, value => value);
                var list = new Method<byte[], byte[]>(MethodType.Unary, "open_shen.admin.v1.AdminService", "ListServers", bytes, bytes);
                var server = new Server();
                server.Services.Add(ServerServiceDefinition.CreateBuilder()
                    .AddMethod(list, (byte[] input, ServerCallContext context) => Task.FromResult(Array.Empty<byte>())).Build());
                int port = server.Ports.Add("127.0.0.1", 0, new SslServerCredentials(new[] { pair }));
                server.Start();
                try { await check(port); }
                finally { await server.KillAsync(); }
            }

            static async Task Connect(int port, string name, string pem, bool accept)
            {
                using var socket = new TcpClient();
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                using var abort = deadline.Token.Register(socket.Close);
                await socket.ConnectAsync(IPAddress.Loopback, port);
                ShenTlsStream tls;
                try { tls = new ShenTlsStream(socket.GetStream(), name, pem); }
                catch (AuthenticationException) when (!accept) { return; }
                using (tls)
                {
                    if (!accept) throw new InvalidOperationException("TLS accepted an invalid peer");
                    // Read concurrently with writing the HTTP/2 preface and an empty SETTINGS frame.
                    byte[] header = new byte[9];
                    var read = tls.ReadAsync(header, 0, header.Length, deadline.Token);
                    byte[] start = Encoding.ASCII.GetBytes("PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n\0\0\0\u0004\0\0\0\0\0");
                    await tls.WriteAsync(start, 0, start.Length, deadline.Token);
                    int n = await read;
                    while (n > 0 && n < header.Length)
                    {
                        int got = await tls.ReadAsync(header, n, header.Length - n, deadline.Token);
                        if (got == 0) break;
                        n += got;
                    }
                    if (n != header.Length || header[3] != 4) throw new InvalidDataException("Missing server SETTINGS");
                    using var cancel = new CancellationTokenSource(150);
                    try
                    {
                        var bytes = new byte[1024];
                        while (await tls.ReadAsync(bytes, 0, bytes.Length, cancel.Token) > 0) { }
                        throw new InvalidOperationException("Expected pending read cancellation");
                    }
                    catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
                }
                tls.Dispose();
                if (tls.CanRead || tls.CanWrite) throw new InvalidOperationException("TLS still open");
            }

            try
            {
                using var issued = Issue();
                using var self = Issue(self: true);
                using var expired = Issue(expired: true);
                using var noSan = Issue(san: false);
                using var clientOnly = Issue(serverAuth: false);
                string selfPem = Pem("CERTIFICATE", self.RawData);
                await WithServer(issued, async port =>
                {
                    File.WriteAllText(file, rootPem);
                    await Connect(port, "localhost", file, true);
                    await Connect(port, "127.0.0.1", file, true);
                    using (var client = new ShenClient($"https://127.0.0.1:{port}", new string('x', 32), caFile: file))
                    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
                    {
                        if (string.IsNullOrEmpty(await client.ProbeAsync(timeout.Token)))
                            throw new InvalidDataException("Empty TLS probe result");
                    }
                    await Connect(port, "127.0.0.2", file, false);
                    await Connect(port, "wrong.invalid", file, false);
                    await Connect(port, "localhost", null, false);
                    File.WriteAllText(file, selfPem);
                    await Connect(port, "localhost", file, false);
                    File.WriteAllText(file, rootPem + "not a certificate");
                    await Connect(port, "localhost", file, false);
                });
                File.WriteAllText(file, rootPem);
                await WithServer(expired, port => Connect(port, "localhost", file, false));
                await WithServer(noSan, port => Connect(port, "localhost", file, false));
                await WithServer(clientOnly, port => Connect(port, "localhost", file, false));
                File.WriteAllText(file, rootPem + selfPem);
                await WithServer(self, port => Connect(port, "localhost", file, true));
            }
            finally { if (File.Exists(file)) File.Delete(file); }
        }
    }
}
