// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    // The thumbnail pack covers popular icons. Never send search terms, local paths or
    // server configuration to the image hosts.
    internal static class OnlineIcons
    {
        private static readonly Dictionary<string, string> Index = ReadIndex();
        private const int MaxBytes = 1024 * 1024;
        private static readonly SemaphoreSlim Connections = new(4);
        private static readonly SemaphoreSlim Decodes = new(3);
        private static readonly object Disk = new();
        private static readonly Dictionary<string, DateTime> Misses = new();
        private static readonly string Folder = Common.GetAppDataFile("IconCache");
        private static int pendingTrim;
        private static CancellationTokenSource session = new();
        private static volatile bool online = true;

        public static bool Enabled
        {
            get => online;
            set
            {
                if (online == value) return;
                online = value;
                CancelSession();
            }
        }

        private static void CancelSession()
        {
            var old = session;
            session = new CancellationTokenSource();
            old.Cancel();
            old.Dispose();
        }

        private static Dictionary<string, string> ReadIndex()
        {
            var entries = new Dictionary<string, string>();
            using var input = typeof(OnlineIcons).Assembly.GetManifestResourceStream("GrasscutterTools.IconIndex");
            using var reader = new StreamReader(input);
            while (reader.ReadLine() is string line)
            {
                int at = line.IndexOf('=');
                if (at > 0) entries[line.Substring(0, at)] = line.Substring(at + 1);
            }
            return entries;
        }

        internal static string AssetName(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            int slash = key.IndexOf('/');
            if (slash < 1 || !int.TryParse(key.Substring(slash + 1), out int id) || id <= 0) return null;
            string kind = key.Substring(0, slash);
            if (kind == "Avatar" && id >= 10000000)
            {
                int n = id % 1000;
                key = "Avatar/" + (n < 100 ? 1000 + n : 4000 + n);
            }
            if (kind == "Artifact")
            {
                int slot = id / 10 % 10;
                return slot is >= 1 and <= 5 && Index.TryGetValue("Artifact/" + (id / 1000), out string relic)
                    ? relic + "_" + slot : null;
            }
            if (Index.TryGetValue(key, out string name)) return name;
            if (kind != "Item") return null;
            if (Index.TryGetValue("Weapon/" + id, out string weapon)) return weapon;
            return "UI_ItemIcon_" + id;
        }

        // ZipArchive entry streams share a seek position. Copy one small PNG under a
        // lock and release it before decoding, without inflating the other entries.
        private static readonly ZipArchive Pack = new(
            typeof(OnlineIcons).Assembly.GetManifestResourceStream("GrasscutterTools.Thumbnails"), ZipArchiveMode.Read);
        private static readonly HashSet<string> Bundled = new(Pack.Entries.Select(entry => entry.Name));

        internal static bool IsBundled(string key) => AssetName(key) is string name && Bundled.Contains(name + ".png");

        // Window icons come from the embedded pack and are available before Show.
        internal static ImageSource BundledThumbnail(string key) =>
            IsBundled(key) ? Thumbnail(AssetName(key)) : null;

        private static ImageSource Thumbnail(string name)
        {
            using var buffer = new MemoryStream();
            lock (Pack)
            {
                using var source = Pack.GetEntry(name + ".png").Open();
                source.CopyTo(buffer);
            }
            return Decode(buffer.ToArray());
        }

        // Callers resolve keys to the trusted asset index before sharing a request.
        internal static async Task<ImageSource> Load(string name, CancellationToken cancellation)
        {
            using var request = CancellationTokenSource.CreateLinkedTokenSource(cancellation, session.Token);
            var token = request.Token;
            try
            {
                bool packaged = Bundled.Contains(name + ".png");
                string file = Path.Combine(Folder, name + ".png");
                // Keep disk hits and embedded icons independent of slow network slots.
                await Decodes.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    var local = await Task.Run(() => packaged ? Thumbnail(name) : ReadDisk(file), token)
                        .ConfigureAwait(false);
                    if (local != null || packaged) return local;
                }
                finally { Decodes.Release(); }
                if (!online || token.IsCancellationRequested) return null;
                lock (Disk)
                    if (Misses.TryGetValue(name, out var retry) && retry > DateTime.UtcNow) return null;

                if (!await Connections.WaitAsync(TimeSpan.FromSeconds(15), token).ConfigureAwait(false)) return null;
                try
                {
                    bool monster = name.StartsWith("UI_MonsterIcon_", StringComparison.Ordinal);
                    string prefix = monster ? "monster/" : name.StartsWith("UI_RelicIcon_", StringComparison.Ordinal) ? "reliquary/" : "";
                    string[] hosts = { "https://gi.yatta.moe/assets/UI/" + prefix, "https://enka.network/ui/" };
                    foreach (string host in hosts)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!online) return null;
                        try
                        {
                            var bytes = await Fetch(host + name + ".png", token).ConfigureAwait(false);
                            token.ThrowIfCancellationRequested();
                            var icon = Decode(bytes);
                            if (icon == null) continue;
                            Store(file, bytes, token);
                            return icon;
                        }
                        catch (WebException ex)
                        {
                            using var response = ex.Response as HttpWebResponse;
                            if (monster || (int?)response?.StatusCode == 429) break;
                        }
                        catch (IOException) { }
                    }
                    lock (Disk)
                    {
                        token.ThrowIfCancellationRequested();
                        if (Misses.Count >= 2048) Misses.Clear();
                        Misses[name] = DateTime.UtcNow.AddMinutes(3);
                    }
                    return null;
                }
                finally { Connections.Release(); }
            }
            catch (Exception) { return null; } // An icon is optional, including when offline.
        }

        private static ImageSource ReadDisk(string file)
        {
            try
            {
                if (File.Exists(file) && new FileInfo(file).Length <= MaxBytes)
                    return Decode(File.ReadAllBytes(file));
            }
            catch (Exception) { /* Redownload a damaged or unreadable cache entry. */ }
            return null;
        }

        private static async Task<byte[]> Fetch(string url, CancellationToken token)
        {
            var request = WebRequest.CreateHttp(url);
            request.UserAgent = "GrasscutterTools/2.0";
            request.AllowAutoRedirect = false;
            request.ServerCertificateValidationCallback = (_, _, _, errors) => errors == SslPolicyErrors.None;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(6500);
            using var abort = timeout.Token.Register(request.Abort);
            using var response = (HttpWebResponse)await request.GetResponseAsync();
            if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > MaxBytes) return null;
            using var stream = response.GetResponseStream();
            using var buffer = new MemoryStream();
            var chunk = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(chunk, 0, chunk.Length, timeout.Token)) > 0)
            {
                if (buffer.Length + read > MaxBytes) return null;
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }

        private static ImageSource Decode(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 33 || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 || bytes[3] != 71) return null;
            for (int pos = 16; pos <= 20; pos += 4)
            {
                int size = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, pos));
                if (size < 1 || size > 2048) return null;
            }
            using var input = new MemoryStream(bytes, false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = Math.Min(144, IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, 16)));
            image.StreamSource = input;
            image.EndInit();
            image.Freeze();
            return image;
        }

        private static void Store(string path, byte[] bytes, CancellationToken token)
        {
            lock (Disk)
            {
                try
                {
                    if (token.IsCancellationRequested) return;
                    Directory.CreateDirectory(Folder);
                    File.WriteAllBytes(path, bytes);
                    if (pendingTrim-- > 0) return;
                    pendingTrim = 24;
                    var files = new DirectoryInfo(Folder).GetFiles("UI_*.png").OrderByDescending(f => f.LastWriteTimeUtc);
                    long total = 0;
                    foreach (var file in files)
                        if ((total += file.Length) > 96L * MaxBytes) file.Delete();
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static Task Clear()
        {
            // An older transfer must not recreate a removed file after the clear.
            CancelSession();
            return Task.Run(() =>
            {
                lock (Disk)
                {
                    Misses.Clear();
                    pendingTrim = 0;
                    if (!Directory.Exists(Folder)) return;
                    foreach (var file in Directory.GetFiles(Folder, "UI_*.png")) File.Delete(file);
                }
            });
        }
    }
}
