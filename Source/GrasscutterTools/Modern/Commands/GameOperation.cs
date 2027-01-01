// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using GrasscutterTools.Game;
using GrasscutterTools.Forms;
using GrasscutterTools.Pages;
using GrasscutterTools.Servers;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal enum OperationKind
    {
        Item, Weapon, Artifact, Avatar, AvatarSkills, Scene, Teleport, Dungeon, Cutscene, QuestAdd, QuestFinish, QuestBoth, Heal, Weather,
        TeamAdd, TeamReplace, TeamRemove, TeamSet, TeamRemoveLast, Restore, Energy, ClearEnemies, DpsStart, DpsStop,
        QuestStatus, QuestList, QuestSkip, Position, OwnedAvatar, Waypoints
    }

    /// <summary>
    /// Represents a player action selected in the shared UI. Only typed actions can
    /// generate native Open-Shen previews here. Pasted commands and history stay separate.
    /// </summary>
    internal sealed class GameOperation
    {
        /// <summary>Only reload tables the detected branch reads from this installation.</summary>
        internal static string Reload(OperationTarget target, Core.Storage.ServerDirectory server, string path)
        {
            if (target.PlayerUid != 0 || server?.Data == null || !System.IO.File.Exists(path)) return null;
            bool shop = Core.Storage.ServerDirectory.Same(path, server.Shop);
            if (target.Family == ServerFamily.AstaPS && shop) return target.WithTarget("/reload shop");
            if (target.Family == ServerFamily.Grasscutter && (shop ||
                Core.Storage.ServerDirectory.Same(path, server.LegacyDrops) ||
                Core.Storage.ServerDirectory.Same(path, server.Banners))) return target.WithTarget("/reload");
            return null;
        }

        /// <summary>Generate only a usage advertised for the selected region and token.</summary>
        internal static string ShenLine(OperationTarget target, ShenCatalog catalog, ShenCommand command, string[] values) =>
            command != null && catalog.Commands.Contains(command) ? command.Build(target, values) : null;

        internal OperationKind Kind;
        internal int Id, Count = 1, Level = 1, Refinement = 1, Constellation, Skill;
        internal string[] Coordinates;
        internal int? Map;
        internal bool TravelAfterSkip, MainQuest;
        internal string AvatarCommand;
        internal int TeamSlot;
        internal int[] TeamMembers;

        /// <summary>Builds the ordered command lines for the selected server and recipient.</summary>
        /// <returns>An empty array when the target cannot represent the requested action.</returns>
        internal string[] Build(OperationTarget target)
        {
            if (Kind == OperationKind.Restore)
            {
                var hp = new GameOperation { Kind = OperationKind.Heal }.Build(target);
                var energy = new GameOperation { Kind = OperationKind.Energy }.Build(target);
                return hp.Concat(energy).ToArray();
            }
            if (target.Capabilities.NativeOnly) return ShenActions.Build(this, target.PlayerUid, target.Capabilities);
            if (!target.UsesOpenCommand || !target.Capabilities.Supports(this)) return Array.Empty<string>();
            var lines = new List<string>();
            void Emit(string command, string args = "") => lines.Add(target.WithTarget($"{command} {args}"));
            switch (Kind)
            {
                case OperationKind.Item:
                    QuickCommands.Item(Emit, Id, Count, Level);
                    break;
                case OperationKind.Weapon:
                    QuickCommands.Weapon(Emit, Id, Count, Level, Refinement);
                    break;
                case OperationKind.Avatar:
                    QuickCommands.Avatar(Emit, Id, Level, Constellation, Skill);
                    break;
                case OperationKind.TeamAdd:
                case OperationKind.TeamReplace when TeamSlot > 0:
                    int avatar = TeamActions.FullId(Id);
                    if (avatar != 0) Emit("/team", Kind == OperationKind.TeamAdd ? $"add {avatar}" : $"set {TeamSlot} {avatar}");
                    break;
                case OperationKind.TeamRemove when TeamSlot > 0:
                    Emit("/team", $"remove {TeamSlot}");
                    break;
                case OperationKind.TeamRemoveLast:
                    Emit("/team", "remove last");
                    break;
                case OperationKind.Scene:
                    if (target.HasSceneCommand) Emit("/scene", Id.ToString());
                    else QuickCommands.Scene(Emit, Id);
                    break;
                case OperationKind.Teleport when Coordinates?.Length == 3:
                    Emit("/tp", string.Join(" ", Coordinates) + (Map.HasValue ? " " + Map : ""));
                    break;
                case OperationKind.Dungeon: Emit("/dungeon", Id.ToString()); break;
                case OperationKind.Cutscene: Emit("/cutscene", Id.ToString()); break;
                case OperationKind.QuestAdd:
                case OperationKind.QuestFinish:
                case OperationKind.QuestBoth:
                    if (Kind != OperationKind.QuestFinish) Emit("/quest", $"add {Id}");
                    if (Kind != OperationKind.QuestAdd) Emit("/quest", $"finish {Id}");
                    break;
                case OperationKind.Heal: Emit("/heal"); break;
                case OperationKind.Energy:
                    Emit(target.Family switch
                    {
                        ServerFamily.AstaPS => "/restore energy",
                        ServerFamily.LunaGC => "/er",
                        _ => "/spawn 2008 x25"
                    });
                    break;
                case OperationKind.ClearEnemies: Emit("/killall"); break;
                case OperationKind.DpsStart when Level is >= 1 and <= 120 && Count is >= 1 and <= 10:
                    Emit("/dps", $"start {Level} {Count}");
                    break;
                case OperationKind.DpsStop: Emit("/dps stop"); break;
                case OperationKind.QuestStatus when Id > 0 && MainQuest && target.Family == ServerFamily.LunaGC:
                    Emit("/quest", "status m" + Id);
                    break;
                case OperationKind.QuestStatus when Id > 0 && !MainQuest:
                    Emit("/quest", (target.Family == ServerFamily.LunaGC ? "status " : "running ") + Id);
                    break;
                case OperationKind.QuestList: Emit("/quest list"); break;
                case OperationKind.QuestSkip when Id > 0:
                    Emit("/quest", $"skip {Id} --steps 1" + (TravelAfterSkip ? " --tp" : ""));
                    break;
                case OperationKind.Position: Emit("/pos"); break;
                case OperationKind.Waypoints when Id >= 0: Emit("/waypoints", Id == 0 ? "list" : Id.ToString()); break;
                case OperationKind.OwnedAvatar when TeamActions.FullId(Id) > 0 && !string.IsNullOrEmpty(AvatarCommand):
                    Emit("/avatar", $"{AvatarCommand} --avatar {TeamActions.FullId(Id)}");
                    break;
            }
            return lines.ToArray();
        }
    }

    internal partial class ConnectionCenter
    {
        internal ShenClient ActiveShen => Connected && Active?.Family == ServerFamily.OpenShen ? shen : null;
    }

    internal partial class Workbench
    {
        internal ServerFamily Family => connections?.Connected == true && connections.Active != null
            ? connections.Active.Family : form.ConnectedHttpFamily;
        internal ServerCapabilities Capabilities => ActiveShen?.Capabilities ?? ServerCapabilities.For(Family);
        internal bool IsShen => Capabilities.NativeOnly;
        internal uint ShenUid => IsShen ? connections.Active.Uid : 0;
        internal ShenClient ActiveShen => connections?.ActiveShen;
        internal object CurrentSession => (object)ActiveShen ?? (Common.OC?.CanInvoke == true ? Common.OC : null);

        internal void PrepareAction(GameOperation action)
        {
            var target = IsShen ? new OperationTarget(Family, ShenUid, capabilities: Capabilities) : FormMain.OpenCommandTarget(Family);
            var lines = action.Build(target);
            if (lines.Length == 0)
            {
                Notify(UnsupportedAction);
                return;
            }
            form.PrepareLines(lines, CurrentSession);
        }

        internal void PrepareShenArtifact(ArtifactBuild piece)
        {
            var session = ActiveShen;
            if (session == null || !session.Capabilities.CustomArtifacts)
            {
                Notify(UnsupportedAction);
                return;
            }
            var line = ShenArtifacts.Artifact(piece, ShenUid, out var error);
            if (string.IsNullOrEmpty(line)) Notify(error ?? UnsupportedAction);
            else form.PrepareLines(new[] { line }, session);
        }

        private string ShenPageHint(BasePage page)
        {
            var available = ActiveShen?.Catalog ?? ShenCatalog.Empty;
            return page switch
            {
                PageHotKey or PageTasks or PageCustomCommands => UiText.Catalog.LocalEditingOnly,
                PageSceneTag => UiText.Catalog.YouCanBrowseOrEditHereThis,
                PageSpawn when !available.CanSpawn => UiText.Shen.BrowseOnly,
                PageSetProp when !available.CanEditPlayer => UiText.Shen.BrowseOnly,
                PageMail when !available.Has(ShenUsage.Mail) => UiText.Shen.BrowseOnly,
                PageSetProp when !available.HasAllPlayerTools => UiText.Shen.LimitedCommands,
                PageManagement when !available.HasAllManagementTools => UiText.Shen.LimitedCommands,
                PageWeather when !available.Has(ShenUsage.Clock) => UiText.Shen.Clock + "  ·  " + UiText.Shen.MissingCommand,
                PageTeams when !Capabilities.TeamSet || !Capabilities.Features.HasFlag(ShenFeatures.Energy) =>
                    UiText.Shen.LimitedCommands,
                _ => null
            };
        }

        private void UpdateServerHint()
        {
            RefreshAutomationCapabilities();
            string hint = IsShen ? ShenPageHint(current) : null;
            ServerHint.Text = hint;
            ServerHint.Visibility = VisibleIf(hint != null && CatalogView.Visibility != Visibility.Visible && !OnConnectionPage);
        }

        internal static string UnsupportedAction => UiText.Catalog.ThisActionIsUnavailableOnTheCurrent;
        internal static string NativeOnly => UiText.Catalog.UseNativeCommands;
    }

    /// <summary>
    /// Binds a preview to its original login or offline recipient. A weak reference
    /// lets the connection expire without retaining its credentials.
    /// </summary>
    internal sealed class CommandOrigin
    {
        private readonly WeakReference<object> session;
        private readonly object login;
        private readonly uint playerUid;
        private readonly decimal? offlineUid;
        private CommandOrigin(object value, decimal? offlineUid = null, ShenInvocation invocation = null)
        {
            Invocation = invocation;
            if (value != null) session = new WeakReference<object>(value);
            if (value is OpenCommand.OpenCommandAPI api)
            {
                Syntax = api.Dialect;
                login = api.Login;
                playerUid = api.PlayerUid;
            }
            this.offlineUid = offlineUid;
            Native = value is ShenClient;
            if (Native) Syntax = ServerFamily.OpenShen;
        }
        internal ShenInvocation Invocation { get; }
        internal static CommandOrigin ForInvocation(ShenClient client, ShenInvocation invocation) =>
            new(client, invocation: invocation);

        internal bool Native { get; }
        internal ServerFamily Syntax { get; } = ServerFamily.Grasscutter;
        /// <summary>Marks incompatible origins so the combined preview cannot run on any session.</summary>
        internal static readonly CommandOrigin Invalid = new(null);
        internal static CommandOrigin Bind(object target) => target == null ? null : new CommandOrigin(target);
        /// <summary>
        /// Records the current login or the saved UID appended to an offline command.
        /// Offline drafts without that suffix have no binding and return <see langword="null"/>.
        /// </summary>
        internal static CommandOrigin Generated(object endpoint, string[] commands)
        {
            if (endpoint != null) return Bind(endpoint);
            var saved = Properties.Settings.Default;
            if (!saved.IsIncludeUID) return null;
            var suffix = " @" + saved.Uid;
            return commands.Any(c => c.EndsWith(suffix, StringComparison.Ordinal))
                ? new CommandOrigin(null, saved.Uid) : null;
        }
        /// <summary>
        /// Checks whether the original login still owns the preview. An offline UID
        /// permits a console session or a player signed in with that same UID.
        /// </summary>
        internal bool Matches(object target) => offlineUid.HasValue
            ? target is OpenCommand.OpenCommandAPI api && (api.PlayerUid == 0 || api.PlayerUid == offlineUid)
            : session != null && session.TryGetTarget(out var value) && value == target &&
              (target is not OpenCommand.OpenCommandAPI http || http.Login == login && http.PlayerUid == playerUid);
        /// <summary>Combines queue bindings and returns <see cref="Invalid"/> for conflicting targets.</summary>
        internal static CommandOrigin Combine(IEnumerable<CommandOrigin> values)
        {
            var origins = values.Distinct().ToArray();
            if (origins.Any(o => o?.Invocation != null)) return Invalid;
            if (origins.Length <= 1) return origins.FirstOrDefault();
            var first = origins.FirstOrDefault(o => o != null && !o.offlineUid.HasValue);
            if (first == null)
            {
                var offline = origins.First(o => o != null);
                return origins.All(o => o == null || o.offlineUid == offline.offlineUid) ? offline : Invalid;
            }
            if (first?.session == null || !first.session.TryGetTarget(out var session)) return Invalid;
            return origins.All(o => o == null ? !first.Native : o.Matches(session)) ? first : Invalid;
        }
    }
}
