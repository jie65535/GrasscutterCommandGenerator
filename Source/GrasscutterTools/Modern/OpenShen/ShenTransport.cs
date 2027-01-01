// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

using Google.Protobuf;
using Http2;
using Http2.Hpack;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    // Only the selected unary methods of open_shen.admin.v1 are exposed to the UI.
    internal sealed class ShenTransport : IShenTransport
    {
        private const string Service = "open_shen.admin.v1.AdminService";
        private const int MaxPayload = 4 * 1024 * 1024;
        private readonly string host, secret, caFile;
        private readonly int port;
        private readonly bool tls;

        internal ShenTransport(string host, int port, bool tls, string token, string caFile)
        {
            this.host = host;
            this.port = port;
            this.tls = tls;
            this.caFile = caFile;
            secret = token;
        }

        public Task<string> CallAsync(string method, string region, uint uid, string line, CancellationToken cancellationToken) =>
            CallAsync(method, Encode(region, uid, line), bytes => Redact(Decode(method, uid, bytes)), cancellationToken);

        public Task<ShenCatalog> ListCommandsAsync(string region, CancellationToken cancellationToken) =>
            CallAsync("ListCommands", Encode(region, 0, null), bytes => ShenDiscovery.Read(bytes, Redact), cancellationToken);

        public async Task<bool> ChangeBannerAsync(string region, ShenSchedule entry, bool remove, CancellationToken cancellationToken)
        {
            bool sending = false;
            try
            {
                return await CallAsync(remove ? "RemoveCalendarEntries" : "SetCalendarEntries",
                    ShenCalendar.Encode(region, entry, remove), bytes => bytes.Length == 0 ? true :
                        throw new InvalidDataException("Expected an empty calendar reply."), cancellationToken,
                    () => sending = true).ConfigureAwait(false);
            }
            catch (Exception ex) when (sending && ex is not Rejected)
            {
                throw new CalendarUnconfirmedException(ex);
            }
        }

        // Each unary call owns its socket. Closing one cancels a blocked handshake
        // or read without retrying a command or interrupting another player's call.
        private async Task<T> CallAsync<T>(string method, byte[] payload,
            Func<byte[], T> decode, CancellationToken cancellationToken, Action sending = null)
        {
            int seconds = method switch { "RunCommand" => 25, "ListCommands" => 3, _ => 10 };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
            using var client = new TcpClient(host.Contains(':') ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork)
            {
                NoDelay = true
            };
            using var registration = deadline.Token.Register(client.Close);
            try
            {
                await client.ConnectAsync(host, port).ConfigureAwait(false);
                deadline.Token.ThrowIfCancellationRequested();
                using Stream wire = tls ? new ShenTlsStream(client.GetStream(), host, caFile) : client.GetStream();
                deadline.Token.ThrowIfCancellationRequested();
                var settings = Settings.Default;
                settings.EnablePush = false;
                settings.MaxHeaderListSize = 32 * 1024;
                var config = new ConnectionConfigurationBuilder(false).UseSettings(settings).Build();
                var io = wire.CreateStreams();
                var connection = new Connection(config, io.ReadableStream, io.WriteableStream, null);
                try
                {
                    var bytes = await Exchange(connection, method, seconds, payload, deadline.Token, sending).ConfigureAwait(false);
                    return decode(bytes);
                }
                finally
                {
                    client.Close();
                    await connection.CloseNow().ConfigureAwait(false);
                }
            }
            catch (Exception) when (deadline.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException(UiText.Shen.RequestTimedOut);
            }
        }

        private async Task<byte[]> Exchange(Connection connection, string method, int seconds, byte[] payload, CancellationToken token, Action sending)
        {
            static HeaderField Header(string name, string value) => new() { Name = name, Value = value };
            var headers = new[]
            {
                Header(":method", "POST"),
                Header(":scheme", tls ? "https" : "http"),
                Header(":authority", (host.Contains(':') ? $"[{host}]" : host) + ":" + port.ToString(CultureInfo.InvariantCulture)),
                Header(":path", "/" + Service + "/" + method),
                Header("te", "trailers"),
                Header("content-type", "application/grpc"),
                Header("grpc-timeout", seconds.ToString(CultureInfo.InvariantCulture) + "S"),
                new HeaderField { Name = "authorization", Value = "Bearer " + secret, Sensitive = true }
            };
            using var rpc = await connection.CreateStreamAsync(headers, false).ConfigureAwait(false);
            // Uncompressed gRPC messages have one flag byte and a big-endian length.
            var frame = new byte[payload.Length + 5];
            Buffer.BlockCopy(BitConverter.GetBytes(IPAddress.HostToNetworkOrder(payload.Length)), 0, frame, 1, 4);
            Buffer.BlockCopy(payload, 0, frame, 5, payload.Length);
            token.ThrowIfCancellationRequested();
            sending?.Invoke();
            await rpc.WriteAsync(new ArraySegment<byte>(frame), true).ConfigureAwait(false);
            var response = (await rpc.ReadHeadersAsync().ConfigureAwait(false)).ToArray();
            using var body = new MemoryStream();
            var buffer = new byte[16384];
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var part = await rpc.ReadAsync(new ArraySegment<byte>(buffer)).ConfigureAwait(false);
                if (body.Length + part.BytesRead > MaxPayload + 5) throw new InvalidDataException("gRPC > 4 MiB");
                body.Write(buffer, 0, part.BytesRead);
                if (part.EndOfStream) break;
            }
            var trailers = await rpc.ReadTrailersAsync().ConfigureAwait(false);
            // A server may reject the request in a single trailers-only HEADERS frame.
            var fields = response.Concat(trailers).ToLookup(h => h.Name, h => h.Value);
            string http = fields[":status"].SingleOrDefault();
            if (http == "401" || http == "403") throw RpcFailure(http == "401" ? 16 : 7, "");
            if (http != "200") throw new InvalidDataException("HTTP " + http);
            string content = fields["content-type"].SingleOrDefault()?.Split(';')[0].Trim();
            if (content != "application/grpc" && content != "application/grpc+proto")
                throw new InvalidDataException("Expected gRPC response.");
            if (!int.TryParse(fields["grpc-status"].SingleOrDefault(), NumberStyles.None,
                CultureInfo.InvariantCulture, out int status)) throw new InvalidDataException("Missing grpc-status.");
            if (status != 0) throw RpcFailure(status, fields["grpc-message"].FirstOrDefault());
            var bytes = body.GetBuffer();
            if (body.Length < 5 || bytes[0] != 0 || IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, 1)) != body.Length - 5)
                throw new InvalidDataException("Invalid unary gRPC response.");
            var reply = new byte[body.Length - 5];
            Buffer.BlockCopy(bytes, 5, reply, 0, reply.Length);
            return reply;
        }

        private sealed class Rejected : InvalidOperationException
        {
            internal Rejected(string message) : base(message) { }
        }

        private InvalidOperationException RpcFailure(int status, string message)
        {
            string title = status switch
            {
                16 => UiText.Shen.InvalidToken,
                7 => UiText.Shen.PermissionDenied,
                4 => UiText.Shen.RequestTimedOut,
                14 => UiText.Shen.UnavailableCheckTheAddressAndCertificate,
                12 => UiText.Shen.UnsupportedServerMethod,
                _ => "gRPC " + status
            };
            string detail = string.IsNullOrWhiteSpace(message) ? "" : "  ·  " + Redact(Uri.UnescapeDataString(message));
            return status is 3 or 5 or 7 or 9 or 12 or 16 ? new Rejected(title + detail) : new InvalidOperationException(title + detail);
        }

        private string Redact(string value) => value.Replace(secret, "***");

        private static byte[] Encode(string region, uint uid, string line)
        {
            using var stream = new MemoryStream();
            using var writer = new CodedOutputStream(stream, true);
            if (region.Length != 0) { writer.WriteRawTag(10); writer.WriteString(region); }
            if (uid != 0)
            {
                // GetPlayerStatus uses packed repeated uint32. RunCommand uses a scalar.
                if (line == null)
                {
                    writer.WriteRawTag(18);
                    writer.WriteLength(CodedOutputStream.ComputeUInt32Size(uid));
                }
                else writer.WriteRawTag(16);
                writer.WriteUInt32(uid);
            }
            if (line != null) { writer.WriteRawTag(26); writer.WriteString(line); }
            writer.Flush();
            return stream.ToArray();
        }

        private string Decode(string method, uint uid, byte[] bytes)
        {
            using var input = new CodedInputStream(bytes);
            var lines = new List<string>();
            uint status = 0;
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                if (tag == 10)
                {
                    if (method == "ListServers") lines.Add(Server(input.ReadBytes()));
                    else if (method == "GetPlayerStatus") lines.Add(Player(input.ReadBytes(), uid));
                    else lines.Add(input.ReadString());
                }
                else if (tag == 24 && method == "RunCommand") status = input.ReadUInt32();
                else input.SkipLastField();
            }

            string result = string.Join(Environment.NewLine, lines);
            if (method == "ListServers")
                return lines.Count > 0 ? result : UiText.Shen.ConnectedNoServerNodes;
            if (method == "GetPlayerStatus")
                return lines.Count == 1 ? result : throw new InvalidDataException($"GetPlayerStatus · UID {uid}");
            // OpReply can carry a command error even when the RPC itself succeeded.
            if (status >= 4)
            {
                // Preserve the server's suggested dungeon IDs. Several instances can
                // share a scene, so never convert a refused teleport automatically.
                if (result.IndexOf("dungeon @", StringComparison.OrdinalIgnoreCase) >= 0)
                    result = UiText.Shen.DungeonHint + Environment.NewLine + result;
                throw new InvalidOperationException(Redact(UiText.Shen.CommandFailed + $" ({status})  ·  " + result));
            }
            if (status == 3) return UiText.Shen.Warning + "  ·  " + result;
            return string.IsNullOrEmpty(result) ? UiText.Shen.ServerReturnedNoText : result;
        }

        private static string Server(ByteString record)
        {
            using var input = record.CreateCodedInput();
            uint tag, id = 0, load = 0, max = 0;
            string kind = "", state = "";
            while ((tag = input.ReadTag()) != 0)
            {
                switch (tag)
                {
                    case 10: kind = input.ReadString(); break;
                    case 16: id = input.ReadUInt32(); break;
                    case 24: load = input.ReadUInt32(); break;
                    case 32: max = input.ReadUInt32(); break;
                    case 42: state = input.ReadString(); break;
                    default: input.SkipLastField(); break;
                }
            }
            return $"{kind} #{id}   ·   {load}/{max}   ·   {state}";
        }

        private static string Player(ByteString record, uint expected)
        {
            using var input = record.CreateCodedInput();
            uint tag, id = 0, state = 0, game = 0, gate = 0;
            while ((tag = input.ReadTag()) != 0)
            {
                switch (tag)
                {
                    case 8: id = input.ReadUInt32(); break;
                    case 16: state = input.ReadUInt32(); break;
                    case 24: game = input.ReadUInt32(); break;
                    case 32: gate = input.ReadUInt32(); break;
                    default: input.SkipLastField(); break;
                }
            }
            if (id != expected) throw new InvalidDataException($"GetPlayerStatus · UID {expected} ≠ {id}");
            var presence = state switch
            {
                1 => UiText.Shen.Offline,
                2 => UiText.Shen.Online,
                3 => UiText.Shen.WaitingForSave,
                _ => UiText.Shen.Unknown + $" ({state})"
            };
            return $"UID {id}  ·  {presence}" + (game == 0 && gate == 0 ? "" : $"  ·  Game #{game} / Gate #{gate}");
        }

    }
}
