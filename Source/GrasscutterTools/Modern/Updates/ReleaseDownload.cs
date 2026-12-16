// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal sealed class ReleaseDownload
    {
        private const string Repository = "jie65535/GrasscutterCommandGenerator";
        private const string Releases = "https://github.com/" + Repository + "/releases/";
        private const string Latest = "https://api.github.com/repos/" + Repository + "/releases/latest";
        internal const string ReleasePage = Releases + "latest";
        internal const string MirrorPage = "https://gitee.com/" + Repository + "/releases";
        internal bool FromMirror { get; }
        private const int MaxBytes = 256 * 1024 * 1024;
        private static readonly Lazy<HttpClient> Client = new(() =>
        {
            // Keep update traffic separate from game servers and their TLS settings.
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ServerCertificateCustomValidationCallback = (_, certificate, _, errors) =>
                    certificate != null && errors == SslPolicyErrors.None
            };
            var http = new HttpClient(handler)
            {
                MaxResponseContentBufferSize = 1024 * 1024,
                Timeout = Timeout.InfiniteTimeSpan
            };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("GrasscutterTools/2");
            return http;
        });

        private readonly HttpClient http;
        private Uri asset;
        private string MirrorUrl(string name) => MirrorPage + "/download/v" + Version + "/" + name;
        private string FileName => "GcTools-v" + Version + ".exe";
        internal Version Version { get; }
        internal string Notes { get; }
        internal long Size { get; private set; }
        internal string Sha256 { get; private set; }
        internal bool CanDownload => asset != null;

        private ReleaseDownload(HttpClient client, JObject release, bool fromMirror = false)
        {
            static string Text(JToken token) => token?.Type == JTokenType.String ? (string)token : null;
            http = client;
            FromMirror = fromMirror;
            var tag = Text(release["tag_name"]);
            // Gitee omits draft on published releases. Require a literal false whenever present.
            var draft = release["draft"];
            if ((draft == null ? !fromMirror : draft.Type != JTokenType.Boolean || (bool)draft) ||
                release["prerelease"]?.Type != JTokenType.Boolean || (bool)release["prerelease"] ||
                string.IsNullOrEmpty(tag) || tag[0] != 'v' ||
                !System.Version.TryParse(tag.Substring(1), out var version) ||
                version.Build < 0 || version.Revision >= 0 || tag != "v" + version)
                throw new InvalidDataException("Invalid stable release.");

            Version = version;
            Notes = Text(release["body"]) ?? "";
            // Gitee omits size and digest. Use HEAD and verify the built-in checksum.
            if (fromMirror) return;
            // A valid announcement can still be read if the executable isn't available.
            if (Text(release["html_url"]) != Releases + "tag/" + tag || release["assets"] is not JArray assets)
                return;
            var files = assets.OfType<JObject>().Where(a =>
                Text(a["name"])?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true).Take(2).ToArray();
            if (files.Length != 1) return;
            var file = files[0];
            string expected = "GcTools-" + tag + ".exe";
            string url = Releases + "download/" + tag + "/" + expected;
            string digest = Text(file["digest"]);
            if (Text(file["name"]) != expected || Text(file["state"]) != "uploaded" ||
                Text(file["browser_download_url"]) != url ||
                file["size"]?.Type != JTokenType.Integer ||
                !long.TryParse(file["size"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out long bytes) ||
                bytes is <= 0 or > MaxBytes || digest == null ||
                !digest.StartsWith("sha256:", StringComparison.Ordinal) || !ValidHash(digest.Substring(7))) return;

            asset = new Uri(url);
            Size = bytes;
            Sha256 = digest.Substring(7).ToLowerInvariant();
        }

        internal static Task<ReleaseDownload> CheckAsync(CancellationToken token) => CheckAsync(Client.Value, token);

        internal static async Task<ReleaseDownload> CheckAsync(HttpClient client, CancellationToken token)
        {
            try { return await ReadLatestAsync(client, token, false).ConfigureAwait(false); }
            catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or TimeoutException)
            {
                return await ReadLatestAsync(client, token, true).ConfigureAwait(false);
            }
        }

        private static async Task<ReleaseDownload> ReadLatestAsync(HttpClient client, CancellationToken token, bool fromMirror)
        {
            token.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            try
            {
                string endpoint = fromMirror ? "https://gitee.com/api/v5/repos/" + Repository + "/releases/latest" : Latest;
                using var response = await client.GetAsync(endpoint, timeout.Token).ConfigureAwait(false);
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new HttpRequestException((fromMirror ? "Gitee" : "GitHub") + " HTTP " + (int)response.StatusCode);
                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                timeout.Token.ThrowIfCancellationRequested();
                var release = JObject.Parse(body, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                var result = new ReleaseDownload(client, release, fromMirror);
                if (fromMirror && release["assets"] is JArray assets)
                    await result.ReadMirrorSize(assets, timeout.Token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return result;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException("Update check timed out.");
            }
        }

        private async Task ReadMirrorSize(JArray assets, CancellationToken token)
        {
            var files = assets.OfType<JObject>().Where(a => a["name"]?.Type == JTokenType.String &&
                ((string)a["name"]).EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (files.Length != 1 || (string)files[0]["name"] != FileName ||
                files[0]["browser_download_url"]?.Type != JTokenType.String ||
                (string)files[0]["browser_download_url"] != MirrorUrl(FileName)) return;
            var url = new Uri(MirrorUrl(FileName));
            try
            {
                using var response = await OpenAssetAsync(url, true, 0, token, true).ConfigureAwait(false);
                if (response.StatusCode != HttpStatusCode.OK || response.Content?.Headers.ContentLength is not long bytes ||
                    bytes is <= 48 or > MaxBytes) return;
                asset = url;
                Size = bytes;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or
                FormatException or TimeoutException or OperationCanceledException)
            {
                // HEAD is optional. Keep the announcement if its time budget expires.
                // ReadLatestAsync checks the caller's cancellation separately.
            }
        }

        private async Task<HttpResponseMessage> OpenAssetAsync(Uri url, bool mirror, long offset, CancellationToken token, bool head = false)
        {
            for (int i = 0; i < 4; i++)
            {
                using var request = new HttpRequestMessage(head ? HttpMethod.Head : HttpMethod.Get, url);
                if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
                using var connect = CancellationTokenSource.CreateLinkedTokenSource(token);
                connect.CancelAfter(TimeSpan.FromSeconds(15));
                HttpResponseMessage response;
                try { response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, connect.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    throw new TimeoutException("Release host did not respond.");
                }
                if (response.StatusCode is HttpStatusCode.OK or HttpStatusCode.PartialContent ||
                    offset > 0 && response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) return response;
                using (response)
                {
                    if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308))
                        throw new HttpRequestException("Release HTTP " + (int)response.StatusCode);
                    var next = response.Headers.Location;
                    if (next == null) throw new InvalidDataException("Missing release redirect.");
                    url = new Uri(url, next);
                    if (url.Scheme != Uri.UriSchemeHttps ||
                        !url.IsDefaultPort || url.UserInfo.Length != 0 || url.Fragment.Length != 0 ||
                        (mirror ? url.Host is not ("gitee.com" or "foruda.gitee.com") :
                            url.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com" or
                                "github-releases.githubusercontent.com")))
                        throw new InvalidDataException("Unexpected release redirect.");
                }
            }
            throw new InvalidDataException("Too many release redirects.");
        }

        private bool MatchesRange(HttpResponseMessage response, long offset)
        {
            var headers = response.Content?.Headers;
            var range = headers?.ContentRange;
            return response.StatusCode == HttpStatusCode.PartialContent && range?.Unit == "bytes" &&
                range.From == offset && range.To == Size - 1 && range.Length == Size &&
                headers.ContentLength == Size - offset && headers.ContentEncoding.Count == 0;
        }

        // Every source must produce the exact same bytes. Never consult a second digest
        // after a GitHub asset download has started.
        internal async Task StageAsync(string destination, IProgress<int> progress, CancellationToken token)
        {
            try
            {
                await DownloadAsync(destination, progress, token, true).ConfigureAwait(false);
            }
            catch (Exception ex) when (!FromMirror && !token.IsCancellationRequested &&
                ex is HttpRequestException or TimeoutException)
            {
                await DownloadAsync(destination, progress, token, true, true).ConfigureAwait(false);
            }
        }

        internal async Task DownloadAsync(string destination, IProgress<int> progress, CancellationToken token,
            bool resume = false, bool useMirror = false)
        {
            if (!CanDownload) throw new InvalidOperationException("No verified download is available.");
            token.ThrowIfCancellationRequested();
            destination = Path.GetFullPath(destination);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            var stop = timeout.Token;
            var path = resume ? PartialPath(destination) : destination;
            bool created = false;
            try
            {
                long offset = 0;
                if (resume && File.Exists(path))
                {
                    var partial = new FileInfo(path);
                    if ((partial.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Invalid partial file.");
                    // A mirror supplies no independent digest. Its checksum must always
                    // come from the HTTPS response, never a pre-existing local file.
                    if (Sha256 != null && partial.Length == Size && VerifyDownload(path))
                    {
                        stop.ThrowIfCancellationRequested();
                        File.Move(path, destination);
                        return;
                    }
                    if (partial.Length >= Size || Sha256 == null && partial.Length > Size - 48) File.Delete(path);
                    else offset = partial.Length;
                }
                var url = useMirror ? new Uri(MirrorUrl(FileName)) : asset;
                var download = await OpenAssetAsync(url, FromMirror || useMirror, offset, stop).ConfigureAwait(false);
                if (offset > 0 && download.StatusCode != HttpStatusCode.OK && !MatchesRange(download, offset))
                {
                    // A rejected range cannot be appended safely. Restart once at the original URL.
                    download.Dispose();
                    stop.ThrowIfCancellationRequested();
                    File.Delete(path);
                    offset = 0;
                    download = await OpenAssetAsync(url, FromMirror || useMirror, offset, stop).ConfigureAwait(false);
                }
                using var response = download;
                if (response.StatusCode == HttpStatusCode.OK) offset = 0; // Some mirrors ignore Range.
                else if (offset == 0) throw new InvalidDataException("Unexpected release range.");
                if (response.Content?.Headers.ContentLength != Size - offset || response.Content.Headers.ContentEncoding.Count != 0)
                    throw new InvalidDataException("Unexpected release size or encoding.");
                // Framework network streams may ignore the read token after receiving headers.
                using var abort = stop.Register(response.Dispose);
                using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                if (resume && offset == 0 && File.Exists(path)) File.Delete(path);
                using (var output = new FileStream(path, offset == 0 ? FileMode.CreateNew : FileMode.Append,
                    FileAccess.Write, FileShare.None, 81920, true))
                {
                    if (output.Length != offset) throw new IOException("Partial download changed.");
                    created = true;
                    var buffer = new byte[81920];
                    long total = offset;
                    int previous = -1;
                    while (true)
                    {
                        int read;
                        try { read = await input.ReadAsync(buffer, 0, buffer.Length, stop).ConfigureAwait(false); }
                        catch (IOException ex) { throw new HttpRequestException("Download interrupted.", ex); }
                        if (read == 0) break;
                        total += read;
                        if (total > Size) throw new InvalidDataException("Release exceeds expected size.");
                        await output.WriteAsync(buffer, 0, read, stop).ConfigureAwait(false);
                        int percent = (int)(total * 99 / Size);
                        if (percent != previous) progress?.Report(previous = percent);
                    }
                    if (total != Size)
                    {
                        if (!resume) throw new InvalidDataException("Incomplete release.");
                        throw new HttpRequestException("Incomplete release.");
                    }
                }
                stop.ThrowIfCancellationRequested();
                if (!VerifyDownload(path)) throw new InvalidDataException("Release verification failed.");
                stop.ThrowIfCancellationRequested();
                if (resume) File.Move(path, destination);
                progress?.Report(100);
            }
            catch (Exception error)
            {
                if (created && (!resume || error is InvalidDataException))
                {
                    try { File.Delete(path); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                token.ThrowIfCancellationRequested();
                if (stop.IsCancellationRequested) throw new TimeoutException("Update download timed out.");
                throw;
            }
        }

        internal string PartialPath(string destination) =>
            Path.Combine(Path.GetDirectoryName(destination), "GcTools-" +
                (FromMirror ? Version + "-" + Size : Sha256) + ".partial");

        // The embedded checksum detects corruption. Publisher trust comes from
        // the fixed HTTPS repository. Pin the full digest for installation.
        private bool VerifyDownload(string path)
        {
            if (FromMirror && Sha256 == null)
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (file.Length != Size || Size <= 48) return false;
                using var sha = SHA256.Create();
                byte[] buffer = new byte[81920];
                long remaining = Size - 48;
                while (remaining > 0)
                {
                    int n = file.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                    if (n == 0) return false;
                    sha.TransformBlock(buffer, 0, n, null, 0);
                    remaining -= n;
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                using var reader = new BinaryReader(file);
                if (System.Text.Encoding.ASCII.GetString(reader.ReadBytes(16)) != "GcTools.SHA256.1" ||
                    !reader.ReadBytes(32).SequenceEqual(sha.Hash)) return false;
                file.Position = 0;
                using var full = SHA256.Create();
                Sha256 = BitConverter.ToString(full.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            }
            return Verify(path, Version, Sha256);
        }

        private static bool ValidHash(string value) => value?.Length == 64 && value.All(Uri.IsHexDigit);

        internal static bool Verify(string path, Version version, string sha256)
        {
            if (string.IsNullOrWhiteSpace(path) || version == null || version.Build < 0 || !ValidHash(sha256)) return false;
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (file.Length is <= 0 or > MaxBytes) return false;
                using var sha = SHA256.Create();
                var hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                if (!string.Equals(hash, sha256, StringComparison.OrdinalIgnoreCase)) return false;
                var identity = AssemblyName.GetAssemblyName(path);
                var expected = version.Revision < 0 ? new Version(version.Major, version.Minor, version.Build, 0) : version;
                return identity.Name == "GrasscutterTools" && identity.Version == expected;
            }
            catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or System.Security.SecurityException)
            {
                return false;
            }
        }
    }
}
