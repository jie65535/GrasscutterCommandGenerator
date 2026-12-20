// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GrasscutterTools.Utils;
using Newtonsoft.Json;

namespace GrasscutterTools.Modern
{
    internal enum ServerFamily { Grasscutter = 0, LunaGC = 1, OpenShen = 3, AstaPS = 4 }

    internal sealed class ServerProfile
    {
        public ServerFamily Family { get; set; }
        public string Address { get; set; }
        public string LocalRoot { get; set; }
        public string Secret { get; set; }
        public bool Console { get; set; }
        public uint Uid { get; set; }
        public string Region { get; set; }
        public string Certificate { get; set; }

        [JsonIgnore] internal bool UsesOpenCommand => Family is ServerFamily.Grasscutter or ServerFamily.LunaGC or ServerFamily.AstaPS;
        [JsonIgnore] internal string Label => Family == ServerFamily.OpenShen ? "Open-Shen" : Family.ToString();
        public override string ToString() => Label + "  ·  " + Address + (Uid > 0 ? "  ·  " + Uid : "");
        internal bool SameAccount(ServerProfile other) =>
            Family == other.Family && Address == other.Address && Console == other.Console &&
            Uid == other.Uid && Region == other.Region;

        // Accept the address handed out by an administrator or the complete plugin URL.
        // Never guess the transport for a public host by attempting plaintext fallback.
        internal static string Normalize(string raw, bool grpc)
        {
            var text = raw?.Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(text) || text.Any(char.IsWhiteSpace) || text.Contains('\\'))
                throw new FormatException();
            if (!text.Contains("://"))
            {
                if (!Uri.TryCreate("http://" + text, UriKind.Absolute, out var test)) throw new FormatException();
                text = (test.IsLoopback ? "http://" : "https://") + text;
            }
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")
                || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query)
                || !string.IsNullOrEmpty(uri.Fragment) || uri.Port <= 0 || string.IsNullOrEmpty(uri.Host))
                throw new FormatException();
            var path = uri.AbsolutePath.TrimEnd('/');
            const string suffix = "/opencommand/api";
            if (!grpc && path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                path = path.Substring(0, path.Length - suffix.Length).TrimEnd('/');
            if (grpc && path.Length != 0) throw new FormatException();
            return uri.GetLeftPart(UriPartial.Authority) + path;
        }

        internal static string DefaultAddress(ServerFamily family) =>
            family == ServerFamily.OpenShen ? "http://127.0.0.1:22400" :
            family is ServerFamily.LunaGC or ServerFamily.AstaPS ? "http://127.0.0.1:8088" :
            "http://127.0.0.1:443";
    }

    // Most recent successful connection first. Protect the endpoint and login together.
    internal sealed class ServerVault
    {
        private readonly string path;
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("GrasscutterTools/connections/v1");
        internal List<ServerProfile> Accounts { get; private set; } = new();
        internal bool Unreadable { get; private set; }

        internal ServerVault(string file = null)
        {
            path = file ?? Common.GetAppDataFile("Connections.dat");
            if (!File.Exists(path)) return;
            try
            {
                if (new FileInfo(path).Length > 512 * 1024) throw new InvalidDataException();
                var data = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
                var accounts = JsonConvert.DeserializeObject<List<ServerProfile>>(Encoding.UTF8.GetString(data));
                if (accounts == null || accounts.Any(p => p == null || !Enum.IsDefined(typeof(ServerFamily), p.Family)
                    || p.Address != ServerProfile.Normalize(p.Address, p.Family == ServerFamily.OpenShen)))
                    throw new InvalidDataException();
                Accounts = accounts;
            }
            catch (Exception ex) when (ex is CryptographicException or IOException or JsonException or FormatException or UnauthorizedAccessException)
            {
                Unreadable = true;
            }
        }

        internal void Store(ServerProfile profile)
        {
            if (Unreadable) throw new InvalidDataException();
            var next = Accounts.Where(p => !p.SameAccount(profile)).ToList();
            next.Insert(0, profile);
            var data = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(next));
            var blob = ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
            if (blob.Length > 512 * 1024) throw new InvalidDataException();
            var temp = path + "." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
            try
            {
                File.WriteAllBytes(temp, blob);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            Accounts = next;
        }
    }
}
