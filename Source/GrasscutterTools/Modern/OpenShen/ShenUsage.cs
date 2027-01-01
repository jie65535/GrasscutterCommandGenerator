// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GrasscutterTools.Core.Player;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Mail;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    // Match complete paths. Different leaves of the same command can have different permissions.
    internal static class ShenUsage
    {
        internal const string Monster = "spawn monster <player> <monster> [affixes...] [x=<count>] [lv=<level>] [ah=<ahead>]";
        internal const string Gadget = "spawn gadget <player> <gadget> [x=<count>] [ah=<ahead>]";
        internal const string Mail = "mail <player> <title> <body> [attachments...] [limit=<limit_type>]";
        internal const string Prop = "prop <player> <prop> <value>";
        internal const string State = "openstate <player> <open_state> [value]";
        internal const string GodOn = "godmode <player> on";
        internal const string GodOff = "godmode <player> off";
        internal const string Hp = "hp <player> <percent>";
        internal const string Clock = "clock <player> <time>";
        internal const string Force = "quest accept <player> <quest> [force]";
        internal const string Fail = "quest fail <player> <quest>";
        internal const string Rollback = "quest rollback <player> <main_quest>";
        internal const string FinishMain = "quest finish-parent <player> <main_quest>";
        internal const string Clear = "quest clear <player> <main_quest>";
        internal const string List = "list";
        internal const string Kick = "kick <player>";
        internal const string Relog = "relog <player>";
        internal const string Mute = "chatban <player> <seconds>";
        internal const string Unmute = "chatban <player> off";
        internal static readonly string[] Maps = { "unlockmap <player> [waypoints]", "unlockmap <player> [statues]",
            "unlockmap <player> [domains]", "unlockmap <player> [world]" };
    }

    /// <summary>Keep argument order, target placement and server spelling out of page controls.</summary>
    internal readonly struct ShenRequest
    {
        private readonly string usage;
        private readonly string[] values;
        internal ShenRequest(string usage, params string[] values)
        {
            this.usage = usage;
            this.values = values;
        }

        internal static ShenRequest Spawn(int id, decimal count, decimal level, string distance)
        {
            if (id <= 0) return default;
            var item = id.ToString(CultureInfo.InvariantCulture);
            string amount = count.ToString(CultureInfo.InvariantCulture);
            string ahead = distance.Trim() == "0" ? "" : distance.Trim();
            if (GameData.Monsters[id] != ItemMap.EmptyName)
                return new ShenRequest(ShenUsage.Monster, item, "", amount, level.ToString(CultureInfo.InvariantCulture), ahead);
            return GameData.Gadgets[id] == ItemMap.EmptyName ? default : new ShenRequest(ShenUsage.Gadget, item, amount, ahead);
        }

        internal static ShenRequest Mail(string title, string body, IReadOnlyList<MailItem> items)
        {
            if (items.Any(a => a.ItemLevel != 1)) return default;
            string attachments = string.Join(" ", items.Select(a => $"{a.ItemId}:{a.ItemCount}"));
            return new ShenRequest(ShenUsage.Mail, title, body, attachments, "");
        }

        internal static ShenRequest Property(PlayerNumber number, int value)
        {
            var text = value.ToString(CultureInfo.InvariantCulture);
            return number.Key == "hp" ? new ShenRequest(ShenUsage.Hp, text) :
                new ShenRequest(ShenUsage.Prop, number.Key == "worldlevel" ? "player_world_level" : number.Key, text);
        }

        internal string Build(OperationSession session)
        {
            if (usage == null || session.Endpoint is not ShenClient client || session.Target.PlayerUid == 0) return null;
            var catalog = client.Catalog;
            var command = catalog.Find(usage);
            var line = GameOperation.ShenLine(session.Target, catalog, command, values);
            return session.Target.AcceptsNativeBatch(new[] { line }) ? line : null;
        }
    }

    /// <summary>
    /// A manually addressed operation is reviewed as one exact line. Its optional default UID
    /// is independent of the connected player and must never carry over to a batch.
    /// </summary>
    internal sealed class ShenInvocation
    {
        internal string Line { get; }
        internal uint Uid { get; }
        internal bool Manual { get; }
        internal string Scope => Uid == 0
            ? (Manual ? UiText.Shen.NoDefaultUID : UiText.Shen.ServerScope)
            : (Manual ? UiText.Shen.Default : "") + "UID " + Uid;

        private ShenInvocation(string line, uint uid, bool manual)
        {
            Line = line;
            Uid = uid;
            Manual = manual;
        }

        internal static ShenInvocation Create(ShenClient client, string player, string raw, ShenCommand command, string[] values)
        {
            uint uid = 0;
            if (command?.Player != false && (command != null || player.Length > 0) &&
                (!uint.TryParse(player, NumberStyles.None, CultureInfo.InvariantCulture, out uid) || uid == 0)) return null;

            var target = new OperationTarget(ServerFamily.OpenShen, uid, capabilities: client.Capabilities);
            string line = command == null ? raw : GameOperation.ShenLine(target, client.Catalog, command, values);
            return ShenClient.ValidLine(line) && !line.Contains('|') ? new ShenInvocation(line, uid, command == null) : null;
        }
    }

    internal partial class Workbench
    {
        internal CommandOrigin PreviewInvocation(ShenInvocation invocation)
        {
            var origin = invocation == null ? null : CommandOrigin.ForInvocation(ActiveShen, invocation);
            form.CommandText = invocation?.Line ?? "";
            form.BindPreview(form.CommandText, origin);
            return origin;
        }

        internal OperationSession PlayerSession => form.CaptureOperationSession();
        internal CommandOrigin CurrentPreview => form.PreviewOrigin;
        internal CommandOrigin OwnedPreview(ShenRequest request) =>
            form.CommandText == request.Build(PlayerSession) && CurrentPreview?.Matches(ActiveShen) == true ? CurrentPreview : null;
        internal bool HasShen(string usage) => ActiveShen?.Catalog.Has(usage) == true;

        internal void PrepareShen(string usage, params string[] values) => PrepareShen(new ShenRequest(usage, values));

        internal void PrepareShen(ShenRequest request)
        {
            var line = request.Build(PlayerSession);
            if (line == null) Notify(UiText.Shen.CheckInput);
            else form.PrepareLines(new[] { line }, ActiveShen);
        }

        // Numeric edits update the dock only. Never let paste, Ctrl or quick mode execute a draft.
        internal CommandOrigin EditShenDraft(ShenRequest request, CommandOrigin previous = null)
        {
            var line = request.Build(PlayerSession);
            if (line == null && (previous == null || form.PreviewOrigin != previous)) return null;
            if (previous != null && previous == form.PreviewOrigin && line == form.CommandText) return previous;
            var origin = line == null ? null : CommandOrigin.Bind(ActiveShen);
            form.CommandText = line ?? "";
            form.BindPreview(form.CommandText, origin);
            return origin;
        }
    }
}
