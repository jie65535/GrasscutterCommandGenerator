// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    // Keep old-version metadata away from WPF's pack URI assembly resolver.
    public sealed class UpdateFixtureWriter : MarshalByRefObject
    {
        public void Write(string folder, string assemblyName, string fileName, Version version)
        {
            var identity = new AssemblyName(assemblyName) { Version = version };
            var builder = AppDomain.CurrentDomain.DefineDynamicAssembly(identity, AssemblyBuilderAccess.Save, folder);
            builder.DefineDynamicModule("OldRelease", fileName).DefineType("OldRelease").CreateType();
            builder.Save(fileName);
        }
    }

    internal partial class Workbench
    {
        private sealed class ReleaseResponses : HttpMessageHandler
        {
            internal readonly List<string> Requests = new();
            internal HttpMethod Method;
            internal long? RangeStart;
            internal Func<HttpResponseMessage> Reply;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Requests.Add(request.RequestUri.AbsoluteUri);
                Method = request.Method;
                RangeStart = request.Headers.Range?.Ranges.Single().From;
                return Task.FromResult(Reply());
            }
        }

        private sealed class ReleaseProgress : IProgress<int>
        {
            internal Action<int> OnReport;
            public void Report(int percent) => OnReport(percent);
        }

        internal static async Task RunReleaseDownloadChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Release download · " + name);
            }
            static async Task Reject<T>(Func<Task> action) where T : Exception
            {
                try { await action(); }
                catch (T) { return; }
                throw new InvalidOperationException("Expected " + typeof(T).Name);
            }
            static string Hash(byte[] bytes)
            {
                using var sha = SHA256.Create();
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            }
            static HttpResponseMessage Redirect(string url)
            {
                var result = new HttpResponseMessage(HttpStatusCode.Found);
                result.Headers.Location = new Uri(url);
                return result;
            }

            var handler = new ReleaseResponses();
            using var client = new HttpClient(handler);
            var assembly = typeof(ReleaseDownload).Assembly;
            var binary = File.ReadAllBytes(assembly.Location);
            var digest = Hash(binary);
            var version = assembly.GetName().Version;
            string tag = "v" + version.ToString(3);
            const string releases = "https://github.com/jie65535/GrasscutterCommandGenerator/releases/";
            string name = "GcTools-" + tag + ".exe";
            string url = releases + "download/" + tag + "/" + name;
            var asset = new JObject
            {
                ["name"] = name, ["state"] = "uploaded", ["size"] = binary.Length,
                ["digest"] = "sha256:" + digest, ["browser_download_url"] = url
            };
            var info = new JObject
            {
                ["draft"] = false, ["prerelease"] = false, ["tag_name"] = tag,
                ["body"] = "notes", ["html_url"] = releases + "tag/" + tag,
                ["assets"] = new JArray(asset, new JObject { ["name"] = name + ".zip" })
            };
            static HttpResponseMessage Json(JObject response) =>
                new(HttpStatusCode.OK) { Content = new StringContent(response.ToString()) };
            Task<ReleaseDownload> Query(JObject response)
            {
                handler.Reply = () => Json(response);
                return ReleaseDownload.CheckAsync(client, CancellationToken.None);
            }
            const string github = "https://api.github.com/repos/jie65535/GrasscutterCommandGenerator/releases/latest";
            const string gitee = "https://gitee.com/api/v5/repos/jie65535/GrasscutterCommandGenerator/releases/latest";
            var release = await Query(info);
            CheckClassicUpdate(release);
            Check(handler.Requests.Single() == github && !release.FromMirror &&
                release.CanDownload && release.Sha256 == digest && release.Size == binary.Length &&
                release.Version.ToString() == version.ToString(3), "metadata only");
            // Gitee's published release omits both draft and html_url. Use the same
            // fallback path as the application, with no request outside this handler.
            var mirror = new JObject
            {
                ["tag_name"] = "v1.15.0", ["prerelease"] = false, ["body"] = "更新游戏资源到 4.6",
                ["assets"] = new JArray()
            };
            int first = handler.Requests.Count;
            await Reject<InvalidDataException>(() => Query(mirror));
            Check(handler.Requests.Skip(first).SequenceEqual(new[] { github }), "missing GitHub draft fails without fallback");
            async Task<ReleaseDownload> Fallback(JObject response, bool simulateTimeout = false)
            {
                int start = handler.Requests.Count;
                handler.Reply = () =>
                {
                    if (handler.Requests.Last() == gitee) return Json(response);
                    if (simulateTimeout) throw new TaskCanceledException("simulated HTTP timeout");
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                };
                var result = await ReleaseDownload.CheckAsync(client, CancellationToken.None);
                Check(handler.Requests.Skip(start).SequenceEqual(new[] { github, gitee }), "one fallback request");
                return result;
            }
            var notice = await Fallback(mirror, true);
            Check(notice.FromMirror && !notice.CanDownload && notice.Version == new Version(1, 15, 0) &&
                notice.Notes == (string)mirror["body"], "timeout falls back to Gitee announcement");
            var linked = await Fallback(info);
            Check(linked.FromMirror && !linked.CanDownload && linked.Sha256 == null && linked.Size == 0,
                "mirror must reference the canonical Gitee asset");
            await Reject<InvalidOperationException>(() => linked.DownloadAsync(null, null, CancellationToken.None));
            foreach (string field in new[] { "draft", "prerelease" })
            {
                var invalid = (JObject)mirror.DeepClone();
                invalid[field] = true;
                await Reject<InvalidDataException>(() => Fallback(invalid));
            }
            first = handler.Requests.Count;
            handler.Reply = () => throw new TaskCanceledException("both endpoints timed out");
            await Reject<TimeoutException>(() => ReleaseDownload.CheckAsync(client, CancellationToken.None));
            Check(handler.Requests.Skip(first).SequenceEqual(new[] { github, gitee }), "mirror timeout stops retrying");
            using (var stop = new CancellationTokenSource())
            {
                first = handler.Requests.Count;
                handler.Reply = () =>
                {
                    stop.Cancel();
                    throw new TaskCanceledException("user closed update window");
                };
                await Reject<OperationCanceledException>(() => ReleaseDownload.CheckAsync(client, stop.Token));
                await Reject<OperationCanceledException>(() => ReleaseDownload.CheckAsync(client, stop.Token));
                Check(handler.Requests.Skip(first).SequenceEqual(new[] { github }), "cancel never falls back or starts another check");
            }
            foreach (var property in new[] { "prerelease", "draft" })
            {
                var invalid = (JObject)info.DeepClone();
                invalid[property] = true;
                await Reject<InvalidDataException>(() => Query(invalid));
            }
            foreach (string badTag in new[] { "v1.2.3-beta", "1.2.3", "v1/2.3", "v1.2" })
            {
                var invalid = (JObject)info.DeepClone();
                invalid["tag_name"] = badTag;
                await Reject<InvalidDataException>(() => Query(invalid));
            }
            foreach (var change in new Action<JObject>[]
            {
                x => x["assets"][0]["size"] = 0,
                x => x["assets"][0]["size"] = long.MaxValue,
                x => x["assets"][0]["name"] = "other.exe",
                x => x["assets"][0]["browser_download_url"] = url + "?other=1",
                x => x["assets"][0]["digest"] = null,
                x => x["assets"][0]["digest"] = "sha256:" + new string('z', 64),
                x => x["assets"][0]["state"] = "new",
                x => ((JArray)x["assets"]).Add(asset.DeepClone())
            })
            {
                var invalid = (JObject)info.DeepClone();
                change(invalid);
                var announcement = await Query(invalid);
                Check(!announcement.CanDownload && announcement.Notes == "notes", "announcement without install");
            }

            string folder = Path.Combine(Path.GetTempPath(), "gct-release-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "new.download");
            Task Download(IProgress<int> progress = null, CancellationToken token = default) => release.DownloadAsync(path, progress, token);
            HttpResponseMessage Bytes(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            try
            {
                handler.Reply = () => Redirect("https://release-assets.githubusercontent.com.invalid/file");
                int requests = handler.Requests.Count;
                await Reject<InvalidDataException>(() => Download());
                Check(handler.Requests.Count == requests + 1 && !File.Exists(path), "reject foreign redirect before making request");
                handler.Reply = () => Bytes(new byte[] { 1, 2, 3 });
                await Reject<InvalidDataException>(() => Download());
                Check(!File.Exists(path), "reject length");
                handler.Reply = () =>
                {
                    var response = Bytes(new byte[] { 1, 2, 3 });
                    response.Content.Headers.ContentLength = binary.Length;
                    return response;
                };
                await Reject<InvalidDataException>(() => Download());
                Check(!File.Exists(path), "remove partial file");
                handler.Reply = () => Bytes(new byte[binary.Length]);
                await Reject<InvalidDataException>(() => Download());
                Check(!File.Exists(path), "remove invalid file");
                handler.Reply = () => Bytes(binary);
                using var cancel = new CancellationTokenSource();
                await Reject<OperationCanceledException>(() => Download(new ReleaseProgress { OnReport = _ => cancel.Cancel() }, cancel.Token));
                Check(!File.Exists(path), "cancel removes partial file");

                var progress = new List<int>();
                const string cdn = "https://release-assets.githubusercontent.com/github-production-release-asset/file";
                handler.Reply = () => handler.Requests.Last() == url ? Redirect(cdn) : Bytes(binary);
                await Download(new ReleaseProgress { OnReport = progress.Add });
                Check(handler.Requests.Last() == cdn && progress.Last() == 100 && progress.SequenceEqual(progress.OrderBy(p => p)) &&
                    ReleaseDownload.Verify(path, version, digest), "downloaded current assembly");
                await Reject<IOException>(() => Download());
                Check(ReleaseDownload.Verify(path, release.Version, digest), "never overwrite or remove existing destination");
                Check(!ReleaseDownload.Verify(path, new Version(0, 0, 0), digest) &&
                    !ReleaseDownload.Verify(path, version, new string('0', 64)), "wrong version or hash");
                var other = typeof(Uri).Assembly;
                Check(!ReleaseDownload.Verify(other.Location, other.GetName().Version, Hash(File.ReadAllBytes(other.Location))),
                    "different assembly identity");

                // Simulate an older install with a metadata-only assembly. The launch
                // callbacks below only inspect local files and never start a process.
                var oldVersion = new Version(1, 21, 0, 0);
                const string localName = "我的 GM 工具.exe";
                string target = Path.Combine(folder, localName);
                void WriteFixture(string assemblyName, string fileName, Version fileVersion = null)
                {
                    var domain = AppDomain.CreateDomain("UpdateFixture");
                    try
                    {
                        var writer = (UpdateFixtureWriter)domain.CreateInstanceFromAndUnwrap(
                            typeof(UpdateFixtureWriter).Assembly.Location, typeof(UpdateFixtureWriter).FullName);
                        writer.Write(folder, assemblyName, fileName, fileVersion ?? oldVersion);
                    }
                    finally { AppDomain.Unload(domain); }
                }
                WriteFixture("GrasscutterTools", "next.exe", new Version(9, 0, 1, 0));
                await CheckUpdateModes(folder, handler, client, release, binary, github, gitee);
                WriteFixture(assembly.GetName().Name, localName);
                var oldBytes = File.ReadAllBytes(target);
                string expectedBackup = target + ".v1.21.0.bak";
                var installer = new UpdateInstall(release, path);
                int launched = 0;
                int? FakeLaunch(string executable)
                {
                    Check(executable == target && ReleaseDownload.Verify(executable, version, digest), "launch installed file");
                    launched++;
                    return null;
                }

                WriteFixture("UnrelatedTool", "unrelated.exe");
                string unrelated = Path.Combine(folder, "unrelated.exe");
                var original = File.ReadAllBytes(unrelated);
                try
                {
                    installer.Install(unrelated, oldVersion, FakeLaunch);
                    Check(false, "same-version unrelated target must be rejected");
                }
                catch (InvalidDataException) { }
                Check(launched == 0 && File.Exists(path) && File.ReadAllBytes(unrelated).SequenceEqual(original),
                    "installation checks old assembly identity before replacement");

                File.AppendAllText(path, "changed after download");
                try
                {
                    installer.Install(target, oldVersion, FakeLaunch);
                    Check(false, "reject tampered file");
                }
                catch (InvalidDataException) { }
                Check(launched == 0 && !File.Exists(expectedBackup) && File.ReadAllBytes(target).SequenceEqual(oldBytes),
                    "tamper check precedes replacement");

                File.WriteAllBytes(path, binary);
                try
                {
                    installer.Install(target, oldVersion, executable =>
                    {
                        FakeLaunch(executable);
                        throw new IOException("simulated launch failure");
                    });
                    Check(false, "report launch failure");
                }
                catch (IOException ex) when (ex.Message == "simulated launch failure") { }
                Check(launched == 1 && !File.Exists(expectedBackup) && File.ReadAllBytes(target).SequenceEqual(oldBytes),
                    "restore previous version after launch failure");

                File.WriteAllBytes(path, binary);
                try
                {
                    installer.Install(target, oldVersion, executable =>
                    {
                        File.Delete(executable);
                        throw new IOException("simulated missing update");
                    });
                    Check(false, "report missing executable during restart");
                }
                catch (IOException ex) when (ex.Message == "simulated missing update") { }
                Check(!File.Exists(expectedBackup) && File.ReadAllBytes(target).SequenceEqual(oldBytes),
                    "missing update restores the previous executable under its original name");

                File.WriteAllBytes(path, binary);
                try
                {
                    installer.Install(target, oldVersion, _ => -1);
                    Check(false, "report early process failure");
                }
                catch (IOException ex) when (ex.Message.Contains("0xFFFFFFFF")) { }
                Check(!File.Exists(expectedBackup) && File.ReadAllBytes(target).SequenceEqual(oldBytes),
                    "nonzero early exit restores the previous executable");

                File.WriteAllBytes(path, binary);
                string backup = installer.Install(target, oldVersion, FakeLaunch);
                Check(launched == 2 && backup == expectedBackup && File.ReadAllBytes(backup).SequenceEqual(oldBytes) &&
                    !File.Exists(path) && ReleaseDownload.Verify(target, version, digest), "install and retain recovery copy");
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}
