// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;


namespace GrasscutterTools.Modern
{
    internal sealed class ShenClient : IDisposable
    {
        private readonly CancellationTokenSource lifetime = new();
        private readonly object gate = new();
        private readonly string token;
        private readonly string caFile;
        private readonly string host;
        private IShenTransport transport;
        private bool disposed;

        internal Uri Endpoint { get; }
        internal string Region { get; }

        internal ShenClient(string endpoint, string token, string region = "", string caFile = null)
        {
            endpoint = endpoint?.Trim() ?? "";
            if (endpoint.Any(c => char.IsControl(c) || c == '\\' || c == '@') ||
                !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
                uri.Host.Length == 0 || uri.Port < 1 || uri.UserInfo != "" || uri.PathAndQuery != "/" ||
                uri.Fragment != "" || endpoint.IndexOfAny(new[] { '?', '#' }) >= 0 ||
                endpoint.Substring(endpoint.IndexOf("://", StringComparison.Ordinal) + 3).TrimEnd('/').Contains('/'))
                throw new ArgumentException(UiText.Shen.EnterAnHTTPOrHTTPSEndpointWithout);

            Endpoint = uri;
            host = uri.IdnHost;
            if (uri.Scheme == Uri.UriSchemeHttp)
            {
                if (host == "localhost") host = "127.0.0.1";
                if (!IPAddress.TryParse(host, out var address) || !IPAddress.IsLoopback(address))
                    throw new ArgumentException(UiText.Shen.RemoteAdministrationRequiresHTTPS);
                host = address.ToString();
            }

            if (token == null || token.Length < 32 || token.Length > 4096 || token.Any(c => c < '!' || c > '~'))
                throw new ArgumentException(UiText.Shen.EnterAnAdminTokenOfAtLeast);
            this.token = token;
            Region = region?.Trim() ?? "";
            static bool Lower(char c) => c is >= 'a' and <= 'z';
            if (Region.Length > 32 || Region == "global" || Region.Length > 0 && (!Lower(Region[0]) ||
                Region.Any(c => !Lower(c) && c != '_' && (c < '0' || c > '9'))))
                throw new ArgumentException(UiText.Shen.RegionMustStartWithALowercaseLetter);
            this.caFile = caFile?.Trim();
            if (!string.IsNullOrEmpty(this.caFile) && (uri.Scheme != Uri.UriSchemeHttps || !File.Exists(this.caFile)))
                throw new ArgumentException(UiText.Shen.CheckTheHTTPSEndpointAndPEMCertificate);
        }

        internal Task<string> ProbeAsync(CancellationToken cancellationToken = default) =>
            Request("ListServers", 0, null, cancellationToken);

        internal Task<string> PlayerStatusAsync(uint uid, CancellationToken cancellationToken = default) =>
            Request("GetPlayerStatus", uid != 0 ? uid : throw new ArgumentOutOfRangeException(nameof(uid)), null, cancellationToken);

        internal Task<string> ExecuteAsync(string command, uint uid = 0, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(command) || command.Any(char.IsControl) || Encoding.UTF8.GetByteCount(command) > 65536)
                throw new ArgumentException(UiText.Shen.EnterASingleOpenShenCommand);
            return Request("RunCommand", uid, command, cancellationToken);
        }

        private async Task<string> Request(string method, uint uid, string line, CancellationToken cancellationToken)
        {
            CancellationTokenSource request;
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException(nameof(ShenClient));
                request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            }
            using (request)
            {
                var ct = request.Token;
                return await Task.Run(async () =>
                {
                    ShenRuntime.EnsureLoaded();
                    ct.ThrowIfCancellationRequested();
                    var channel = GetTransport(ct);
                    return await channel.CallAsync(method, Region, uid, line, ct).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private IShenTransport GetTransport(CancellationToken ct)
        {
            lock (gate)
            {
                ct.ThrowIfCancellationRequested();
                if (disposed) throw new ObjectDisposedException(nameof(ShenClient));
                return transport ??= new ShenTransport(host, Endpoint.Port, Endpoint.Scheme == Uri.UriSchemeHttps, token, caFile);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
            }
            lifetime.Cancel();
            lifetime.Dispose();
        }
    }

    internal interface IShenTransport
    {
        Task<string> CallAsync(string method, string region, uint uid, string line, CancellationToken cancellationToken);
    }
}
