// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GrasscutterTools.Properties;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static async Task CheckUpdateModes(string folder, ReleaseResponses server, HttpClient client,
            ReleaseDownload githubAsset, byte[] binary, string github, string gitee)
        {
            static void Check(bool condition, string detail)
            {
                if (!condition) throw new InvalidOperationException("Update session · " + detail);
            }
            const string mirror = ReleaseDownload.MirrorPage + "/download/v9.0.1/GcTools-v9.0.1.exe";
            const string cdn = "https://foruda.gitee.com/fixture";
            byte[] original = File.ReadAllBytes(Path.Combine(folder, "next.exe"));
            using var hash = SHA256.Create();
            var stamped = original.Concat(Encoding.ASCII.GetBytes("GcTools.SHA256.1"))
                .Concat(hash.ComputeHash(original)).ToArray();
            byte[] bytes = stamped;
            string target = Path.Combine(folder, "mirror.download");
            var release = new JObject
            {
                ["tag_name"] = "v9.0.1", ["prerelease"] = false,
                ["assets"] = new JArray(new JObject
                {
                    ["name"] = "GcTools-v9.0.1.exe", ["browser_download_url"] = mirror
                })
            };
            int downloads = 0;
            bool rangeSupported = true;
            HttpResponseMessage Reply()
            {
                var url = server.Requests.Last();
                if (url == github) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                if (url == gitee) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(release.ToString()) };
                if (url == mirror) return new HttpResponseMessage(HttpStatusCode.Found)
                    { Headers = { Location = new Uri(cdn) } };
                Check(url == cdn, "follow official redirect");
                if (server.Method == HttpMethod.Head)
                    return new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = new ByteArrayContent(Array.Empty<byte>()) { Headers = { ContentLength = stamped.Length } } };
                downloads++;
                if (rangeSupported && server.RangeStart is long start)
                {
                    var part = new ByteArrayContent(bytes.Skip((int)start).ToArray());
                    part.Headers.ContentRange = new ContentRangeHeaderValue(start, bytes.Length - 1, bytes.Length);
                    return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = part };
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }
            server.Reply = Reply;
            Task<ReleaseDownload> Query(CancellationToken token) => ReleaseDownload.CheckAsync(client, token);
            var next = await Query(default);
            Check(next.CanDownload && next.FromMirror && next.Sha256 == null && downloads == 0, "HEAD only");
            server.Reply = () => server.Method == HttpMethod.Head ? throw new TaskCanceledException() : Reply();
            var notice = await Query(default);
            Check(notice.Version == next.Version && !notice.CanDownload, "HEAD timeout preserves mirror announcement");
            using (var cancel = new CancellationTokenSource())
            {
                server.Reply = () =>
                {
                    if (server.Method == HttpMethod.Head) cancel.Cancel();
                    return Reply();
                };
                try
                {
                    await Query(cancel.Token);
                    Check(false, "explicit cancellation during HEAD");
                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
            }
            server.Reply = Reply;
            string partial = next.PartialPath(target);
            bytes = (byte[])stamped.Clone();
            bytes[128] ^= 1;
            try
            {
                await next.StageAsync(target, null, default);
                Check(false, "reject corrupt mirror executable");
            }
            catch (InvalidDataException) { }
            Check(!File.Exists(target) && !File.Exists(partial), "discard corrupt bytes");
            bytes = stamped;
            foreach (var ranges in new[] { true, false })
            {
                rangeSupported = ranges;
                File.WriteAllBytes(partial, bytes.Take(317).ToArray());
                await next.StageAsync(target, null, default);
                Check(server.RangeStart == 317 && !File.Exists(partial) &&
                    ReleaseDownload.Verify(target, next.Version, next.Sha256), "resume or restart on HTTP 200");
                File.Delete(target);
            }

            foreach (bool rejected in new[] { true, false })
            {
                int attempts = 0;
                server.Reply = () =>
                {
                    if (server.Requests.Last() != cdn) return Reply();
                    attempts++;
                    if (server.RangeStart == null) return Reply();
                    if (rejected) return new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable);
                    var part = new ByteArrayContent(bytes);
                    part.Headers.ContentRange = new ContentRangeHeaderValue(0, bytes.Length - 1, bytes.Length);
                    return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = part };
                };
                File.WriteAllBytes(partial, bytes.Take(317).ToArray());
                await next.StageAsync(target, null, default);
                Check(attempts == 2 && server.RangeStart == null && !File.Exists(partial) &&
                    ReleaseDownload.Verify(target, next.Version, next.Sha256), "restart rejected range exactly once");
                File.Delete(target);
            }
            server.Reply = Reply;

            async Task<ReleaseDownload> GitHubVersion(string version)
            {
                const string releases = "https://github.com/jie65535/GrasscutterCommandGenerator/releases/";
                string name = "GcTools-v" + version + ".exe";
                var info = new JObject
                {
                    ["tag_name"] = "v" + version, ["draft"] = false, ["prerelease"] = false,
                    ["html_url"] = releases + "tag/v" + version,
                    ["assets"] = new JArray(new JObject
                    {
                        ["name"] = name, ["size"] = binary.Length, ["state"] = "uploaded",
                        ["digest"] = "sha256:" + githubAsset.Sha256,
                        ["browser_download_url"] = releases + "download/v" + version + "/" + name
                    })
                };
                server.Reply = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(info.ToString()) };
                try { return await Query(default); }
                finally { server.Reply = Reply; }
            }

            var oldMode = Settings.Default.UpdateMode;
            var ignored = Settings.Default.CheckedLastVersion;
            var last = Settings.Default.LastRunVersion;
            try
            {
                Settings.Default.CheckedLastVersion = "";
                using (var versions = new UpdateSession(Query))
                {
                    var pinned = await GitHubVersion("9.0.1");
                    versions.Offer(pinned);
                    Check(pinned.CanDownload && versions.Offer(next) == pinned, "retain the GitHub digest for an equal mirror");
                    var newer = await GitHubVersion("9.1.0");
                    versions.Offer(newer);
                    Check(versions.Offer(next) == newer, "do not offer a lagging mirror");
                    versions.Skip(next);
                    Check(versions.Available == newer && Settings.Default.CheckedLastVersion == "", "ignore stale skip");
                }
                using var session = new UpdateSession(Query);
                int requests = server.Requests.Count;
                session.SetMode(UpdateMode.Manual);
                await session.Start();
                Check(server.Requests.Count == requests, "manual startup offline");
                session.SetMode(UpdateMode.Notify);
                int count = downloads;
                await session.Start();
                Check(session.ShowBadge && session.Available.CanDownload && downloads == count, "notify without download");
                session.SetMode(UpdateMode.Automatic);
                Settings.Default.CheckedLastVersion = "9.0.1";
                await session.Start();
                Check(downloads == count, "skip selected version");
                Settings.Default.CheckedLastVersion = "";
                bool started = false;
                session.Changed += () => started |= session.Downloading;
                await session.Start();
                Check(started && !session.Downloading && downloads == count + 1 &&
                    UpdateInstall.Pending?.Release == session.Available && session.Failure == null, "ready on exit");
                session.SetMode(UpdateMode.Notify);
                Check(UpdateInstall.Pending == null, "changing to notify cancels automatic installation");
                session.SetMode(UpdateMode.Automatic);
                await session.Start();
                session.Skip(session.Available);
                Check(!session.ShowBadge && UpdateInstall.Pending == null &&
                    Settings.Default.CheckedLastVersion == "9.0.1", "skip staged update");
                int downloaded = downloads;
                using (var restart = new UpdateSession(Query))
                {
                    await restart.Start();
                    Check(!restart.ShowBadge && downloads == downloaded, "skip survives a new session");
                }
                Settings.Default.CheckedLastVersion = "";
                using (var skipped = new UpdateSession(Query))
                {
                    skipped.Changed += () =>
                    {
                        if (skipped.Downloading && skipped.Available != null) skipped.Skip(skipped.Available);
                    };
                    await skipped.Start();
                    Check(!skipped.ShowBadge && UpdateInstall.Pending == null && skipped.Failure == null &&
                        Settings.Default.CheckedLastVersion == "9.0.1", "skip while downloading");
                }
                Settings.Default.CheckedLastVersion = "";
                using var interrupted = new UpdateSession(Query);
                interrupted.SetMode(UpdateMode.Automatic);
                interrupted.Changed += () =>
                {
                    if (interrupted.Downloading && interrupted.Mode == UpdateMode.Automatic)
                        interrupted.SetMode(UpdateMode.Manual);
                };
                await interrupted.Start();
                Check(!interrupted.Downloading && UpdateInstall.Pending == null && interrupted.Failure == null,
                    "manual mode cancels in-flight download");
            }
            finally
            {
                UpdateInstall.Cancel();
                Settings.Default.UpdateMode = oldMode;
                Settings.Default.CheckedLastVersion = ignored;
                Settings.Default.LastRunVersion = last;
            }

            server.Reply = () => server.Requests.Last().StartsWith(ReleaseDownload.MirrorPage, StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(binary) }
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            await githubAsset.StageAsync(target, null, default);
            Check(ReleaseDownload.Verify(target, githubAsset.Version, githubAsset.Sha256),
                "retain GitHub digest when only the CDN is unreachable");
            File.Delete(target);
        }
    }
}
