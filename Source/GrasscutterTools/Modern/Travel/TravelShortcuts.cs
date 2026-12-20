// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.Modern;
using GrasscutterTools.Servers;
using P = GrasscutterTools.UiText.Play;

namespace GrasscutterTools.Modern
{
    internal static class TripText
    {
        // Parse the whole clipboard value. A command group or another player's
        // selector must never be interpreted as a destination.
        internal static GameOperation Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 180 || text.IndexOfAny(new[] { '|', '@' }) >= 0) return null;
            string value = text.Trim().Replace('，', ',').Replace('：', ':');
            value = Regex.Replace(value, @"^/?tp\s+(?:pos\s+)?", "", RegexOptions.IgnoreCase);
            if (value.StartsWith("x", StringComparison.OrdinalIgnoreCase))
            {
                var labels = Regex.Match(value, @"^x\s*:\s*([+-]?\d+)[ ,\s]+y\s*:\s*([+-]?\d+)[ ,\s]+z\s*:\s*([+-]?\d+)$",
                    RegexOptions.IgnoreCase);
                if (!labels.Success) return null;
                value = labels.Result("$1 $2 $3");
            }
            var parts = Regex.Split(value, @"\s*,\s*|\s+");
            if (parts.Length is not (3 or 4)) return null;
            var coords = new string[3];
            for (int i = 0; i < 3; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n)) return null;
                coords[i] = n.ToString(CultureInfo.InvariantCulture);
            }
            int map = 0;
            if (parts.Length == 4 && (!int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out map) || map <= 0))
                return null;
            return new GameOperation { Kind = OperationKind.Teleport, Coordinates = coords, Map = map == 0 ? null : map };
        }

        internal static string Describe(GameOperation trip) =>
            string.Join(" ", trip.Coordinates) + (trip.Map.HasValue ? " " + trip.Map : "");
    }

    internal partial class Workbench
    {
        private Button TripCopy(Func<GameOperation> read)
        {
            var copy = ToolButton(null, P.CopyPoint);
            copy.HorizontalAlignment = HorizontalAlignment.Left;
            void Copy(bool command)
            {
                var trip = read();
                if (trip == null) return;
                if (!command) { CopyValue(TripText.Describe(trip)); return; }
                var line = trip.Build(new OperationTarget(Family, ShenUid, capabilities: Capabilities)).SingleOrDefault();
                if (line != null) CopyValue(line);
            }
            copy.Click += (_, _) => Copy(false);
            copy.ContextMenu = new ContextMenu();
            copy.ContextMenu.Items.Add(MenuAction(P.CopyCommand, () => Copy(true)));
            return copy;
        }

    }
}

namespace GrasscutterTools.Forms
{
    internal partial class FormMain
    {
        private readonly List<GameOperation> recentTrips = new();
        private OperationSession tripOwner;
        internal event Action TripChanged;

        internal IReadOnlyList<GameOperation> Trips()
        {
            if (recentTrips.Count > 0 && !tripOwner.IsCurrent(CaptureOperationSession())) recentTrips.Clear();
            return recentTrips;
        }

        private void RememberTrip(OperationSession session, string command)
        {
            string line = command.TrimStart('/');
            if (!line.StartsWith("tp ", StringComparison.OrdinalIgnoreCase)) return;
            if (session.Native)
            {
                string prefix = "tp @" + session.Target.PlayerUid + " ";
                if (!line.StartsWith(prefix, StringComparison.Ordinal)) return;
                line = line.Substring(prefix.Length);
            }
            else if (session.Target.ConsoleUid.HasValue)
            {
                string suffix = " @" + session.Target.ConsoleUid;
                if (!line.EndsWith(suffix, StringComparison.Ordinal)) return;
                line = line.Substring(0, line.Length - suffix.Length);
            }
            var trip = TripText.Parse(line);
            if (trip == null) return;
            if (!tripOwner.IsCurrent(session)) recentTrips.Clear();
            tripOwner = session;
            recentTrips.RemoveAll(t => t.Map == trip.Map && t.Coordinates.SequenceEqual(trip.Coordinates));
            recentTrips.Insert(0, trip);
            if (recentTrips.Count > 10) recentTrips.RemoveAt(10);
            TripChanged?.Invoke();
        }
    }
}
