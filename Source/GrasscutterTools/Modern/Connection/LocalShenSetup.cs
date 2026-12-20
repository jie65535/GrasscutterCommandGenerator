// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using GrasscutterTools.Core.Storage;
using static GrasscutterTools.Core.Storage.ServerDirectory;

namespace GrasscutterTools.Modern
{
    internal partial class PluginGuide
    {
        // Accept the simple tables in the shipped all-in-one example. Ambiguous TOML
        // (including quoted tables, multiline strings or duplicate keys) stays manual.
        private sealed class ShenSettings
        {
            internal bool Server, Admin, Tls;
            internal int Tokens;
            internal string Listen, Token, Variable;
        }

        private static string ReadToml(Stream stream)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return new UTF8Encoding(false, true).GetString(copy.ToArray());
        }

        private static ShenSettings ParseShen(string text, bool readSecret)
        {
            var result = new ShenSettings();
            var keys = new HashSet<string>();
            var tables = new HashSet<string>();
            string table = "";
            using var reader = new StringReader(text.TrimStart('\uFEFF'));
            while (reader.ReadLine() is string raw)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.Contains("\"\"\"") || line.Contains(new string('\'', 3))) return null;
                if (line[0] == '[')
                {
                    var heading = Regex.Match(line, @"^\[\s*([a-zA-Z0-9_.-]+)\s*\]\s*(?:#.*)?$");
                    if (Regex.IsMatch(line, @"^\[\[\s*admin\.tokens\s*\]\]\s*(?:#.*)?$"))
                    {
                        if (!result.Admin) return null;
                        result.Tokens++;
                        table = "admin.tokens";
                    }
                    else if (heading.Success)
                    {
                        table = heading.Groups[1].Value;
                        if (!tables.Add(table)) return null;
                        if (table == "server") result.Server = true;
                        if (table == "admin") result.Admin = true;
                        if (table.StartsWith("admin.", StringComparison.Ordinal))
                        {
                            if (!result.Admin || table != "admin.tls") return null;
                            result.Tls = true;
                        }
                    }
                    else return null;
                    keys.Clear();
                    continue;
                }
                var field = Regex.Match(line, @"^([a-zA-Z0-9_-]+)\s*=\s*(.+)$");
                if (!field.Success || table.Length == 0) return null;
                string key = field.Groups[1].Value;
                if (!keys.Add(key)) return null;
                if (table == "admin" && key is "tokens" or "tls") return null;
                if (!(table == "admin" && key == "listen" || table == "admin.tokens" && key is "token" or "token_env"))
                    continue;
                var literal = Regex.Match(field.Groups[2].Value, @"^([""'])([^""'\\\s]+)\1\s*(?:#.*)?$");
                if (!literal.Success) return null;
                string value = literal.Groups[2].Value;
                if (key == "listen") result.Listen = value;
                else if (key == "token_env") result.Variable = value;
                else result.Token = readSecret ? value : "";
            }
            return result;
        }

        private static void InspectShen(Inspection plan, Stream config)
        {
            var settings = ParseShen(ReadToml(config), false);
            plan.Note = UiText.Help.NoLocalAdminListenerRecognizedCheckThe;
            plan.PluginNote = UiText.Help.LocalShenManual;
            if (settings == null) return;
            if (!settings.Admin)
            {
                if (!settings.Server) return;
                plan.CanEnable = true;
                plan.Note = UiText.Help.LocalShenOff;
                plan.PluginNote = UiText.Help.LocalShenPlan;
                return;
            }
            string listen = settings.Listen ?? "127.0.0.1:22400";
            int colon = listen.LastIndexOf(':');
            if (colon < 0 || !int.TryParse(listen.Substring(colon + 1), out int port)) return;
            string address = listen.Substring(0, colon);
            if (!settings.Tls && address is not ("127.0.0.1" or "[::1]")) return;
            plan.Host = LocalAddress(address, port, settings.Tls);
            if (plan.Host == null) return;
            plan.Note = "open-shen.toml   ·   " + plan.Host;
            plan.CanLogin = !settings.Tls && settings.Tokens == 1 &&
                (settings.Token != null && settings.Variable == null ||
                 settings.Token == null && settings.Variable == "OPEN_SHEN_ADMIN_TOKEN");
            plan.PluginNote = plan.CanLogin
                ? settings.Variable == null ? UiText.Help.LocalShenReady : UiText.Help.LocalEnv
                : UiText.Help.LocalShenManual;
        }

        private static string CurrentToml(Inspection plan)
        {
            string file = Path.Combine(plan.Root, "open-shen.toml");
            RequireLocal(file, false);
            using var input = File.OpenRead(file);
            if (input.Length > 1048576 || Fingerprint(input) != plan.Snapshot) throw new IOException();
            return ReadToml(input);
        }

        private static string ShenSecret(Inspection plan)
        {
            var config = ParseShen(CurrentToml(plan), true);
            // A server-supplied name must never become an arbitrary environment lookup.
            string secret = config.Variable == "OPEN_SHEN_ADMIN_TOKEN"
                ? Environment.GetEnvironmentVariable("OPEN_SHEN_ADMIN_TOKEN") : config.Token;
            if (secret == null || secret.Length < 32) throw new InvalidDataException();
            return secret;
        }

        private static string EnableShen(Inspection plan)
        {
            string file = Path.Combine(plan.Root, "open-shen.toml");
            string text = CurrentToml(plan);
            string backup = Backup(file);
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            string block = string.Join(nl, "", "", "[admin]", "listen = \"127.0.0.1:22400\"",
                "[[admin.tokens]]", "name = \"gctools\"", "token = \"" + NewSecret() + "\"",
                "permissions = \"*\"", "");
            AtomicFile.WriteText(file, text + block, backup: backup);
            return backup;
        }
    }
}
