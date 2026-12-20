// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Linq;
using GrasscutterTools.Modern;

namespace GrasscutterTools.Servers
{
    /// <summary>
    /// Captures the server family and recipient for command generation. A player login
    /// takes precedence over the saved console UID, which also applies to offline drafts.
    /// </summary>
    internal readonly struct OperationTarget
    {
        internal ServerFamily Family { get; }
        internal uint PlayerUid { get; }
        internal decimal? ConsoleUid { get; }
        internal ServerCapabilities Capabilities { get; }
        internal bool UsesOpenCommand => Capabilities.UsesOpenCommand;
        internal bool HasSceneCommand => Capabilities.SceneCommand;

        internal OperationTarget(ServerFamily family, uint playerUid, decimal? consoleUid = null,
            ServerCapabilities? capabilities = null)
        {
            Family = family;
            Capabilities = ServerCapabilities.For(family, capabilities?.Features ?? ShenFeatures.None);
            PlayerUid = playerUid;
            ConsoleUid = playerUid == 0 && family != ServerFamily.OpenShen ? consoleUid : null;
        }

        /// <summary>Appends the console UID only when the command contains no explicit target.</summary>
        internal string WithTarget(string command)
            => Address(command, true);

        internal string Address(string command, bool generated)
        {
            command = command.Trim();
            string verb = command.Split(' ')[0].TrimStart('/').ToLowerInvariant();
            if (Family == ServerFamily.AstaPS)
            {
                if (generated) command = AstaCommands.Format(command);
                if (verb is "list" or "players" or "reload" || command == "/player list") return command;
                if (verb is "say" or "sayto" or "sendmessage" or "mail" or "sendmail" or "announce" or "a")
                    return command;
            }
            if (verb is "account" or "stop" or "shutdown" or "reload") return command;
            return ConsoleUid.HasValue && !command.Contains("@") ? $"{command} @{ConsoleUid}" : command;
        }

        /// <summary>
        /// Checks the entire Open-Shen batch before dispatch. Each line must contain
        /// exactly one target matching <see cref="PlayerUid"/>.
        /// </summary>
        internal bool AcceptsNativeBatch(string[] commands)
        {
            if (Family != ServerFamily.OpenShen || PlayerUid == 0 || commands.Length == 0) return false;
            string expected = "@" + PlayerUid.ToString(CultureInfo.InvariantCulture);
            foreach (string line in commands)
            {
                if (string.IsNullOrWhiteSpace(line) || line.Contains("|") || line.Any(char.IsControl)) return false;
                int at = line.IndexOf('@');
                if (at < 1 || line[at - 1] != ' ' || line.LastIndexOf('@') != at) return false;
                int end = at + expected.Length;
                if (end > line.Length || (end < line.Length && line[end] != ' ') ||
                    string.CompareOrdinal(line, at, expected, 0, expected.Length) != 0) return false;
            }
            return true;
        }
    }
}
