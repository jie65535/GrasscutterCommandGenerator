// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using GrasscutterTools.Forms;
using GrasscutterTools.Game;
using GrasscutterTools.Servers;
using GrasscutterTools.Utils;
using Newtonsoft.Json;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static string LoadoutEntry => UiText.Builds.Loadouts;

        private LoadoutPicker loadoutPicker;
        private LoadoutStudio loadoutEditor;
        private bool loadoutFromPicker;
        private CatalogVisit loadoutSearch;
        private bool InLoadout => EditorSlot.Visibility == Visibility.Visible &&
            EditorSlot.Content is LoadoutPicker or LoadoutStudio;

        private void EnterLoadout(object content)
        {
            if (!InLoadout)
            {
                RememberCatalog();
                suspendedPage = null;
                suspendedFocus = null;
                SetEditorVisible(false);
                current = null;
                TravelBar.Visibility = Visibility.Collapsed;
                DockBar.Visibility = Connection.Visibility = Visibility.Visible;
                CatalogView.Visibility = Dashboard.Visibility = Visibility.Collapsed;
                EditorSlot.Visibility = Visibility.Visible;
            }
            Title.Text = LoadoutEntry;
            EditorSlot.Content = content;
            Highlight();
            EnterPage();
            if (loadoutLink != null) Motion.Glint(loadoutLink);
        }

        private void PickLoadoutCharacter()
        {
            if (loadoutPicker == null)
            {
                // Start parsing bundled builds while the player is still choosing a character.
                _ = CommunityBuilds.Bundled.Value;
                loadoutPicker = new LoadoutPicker();
                loadoutPicker.Selected += SelectLoadoutCharacter;
                loadoutPicker.Cancelled += GoBack;
            }
            EnterLoadout(loadoutPicker);
            loadoutPicker.Query.Focus();
        }

        private void SelectLoadoutCharacter(int avatarId) =>
            ShowLoadout(new Loadout { AvatarId = avatarId, IncludeAvatar = false });

        private void OpenLoadout(int avatarId)
        {
            int Value(string key, int fallback) => fields.TryGetValue(key, out var field)
                && int.TryParse(field.Input.Text, out int n) && n >= field.Min && n <= field.Max ? n : fallback;
            ShowLoadout(new Loadout
            {
                AvatarId = avatarId, Level = Value("Level", 90),
                Constellation = Value("Constellation", 6), Skill = Value("Skill", 10)
            });
        }

        private OperationTarget LoadoutTarget => IsShen
            ? new OperationTarget(Family, ShenUid, capabilities: Capabilities)
            : FormMain.OpenCommandTarget(Family);

        private void RefreshLoadoutTarget() =>
            loadoutEditor?.SetDeliveryTarget(CurrentSession, LoadoutTarget, form.AutoExecute);

        private async void PrepareLoadout(string[] commands, bool fill)
        {
            var editor = loadoutEditor;
            var target = LoadoutTarget;
            if (!editor.MatchesDelivery(CurrentSession, target, form.AutoExecute) ||
                IsShen && (ActiveShen == null || !target.AcceptsNativeBatch(commands)))
            {
                RefreshLoadoutTarget();
                editor.ReviewChanges();
                Notify(CommandDock.ChangedConnection);
                return;
            }

            var source = editor.DeliveryOrigin ?? CommandOrigin.Generated(null, commands);
            if (!fill) DockBar.AppendDrafts(commands, source);
            else if (form.AutoExecute)
            {
                editor.SetDelivering(true);
                try { await form.ExecuteQuickAsync(commands, source); }
                finally { editor.SetDelivering(false); }
            }
            else
            {
                form.FillLoadout(string.Join(" | ", commands), source);
                DockBar.Prepared();
            }
        }

        private void ShowLoadout(Loadout start)
        {
            try
            {
                if (loadoutEditor == null)
                {
                    loadoutEditor = new LoadoutStudio(start, ActiveShen, ShenUid);
                    loadoutEditor.KeyDown += (_, e) =>
                    {
                        if (e.Key != System.Windows.Input.Key.Escape) return;
                        e.Handled = true;
                        GoBack();
                    };
                    loadoutEditor.Prepared += PrepareLoadout;
                }
                else loadoutEditor.SwitchCharacter(start.AvatarId, start);
                if (loadoutEditor.CharacterId != start.AvatarId) return;
                RefreshLoadoutTarget();
                // The same editor can be opened from the character catalog, quick search or the picker.
                loadoutFromPicker = InLoadout && EditorSlot.Content is LoadoutPicker;
                loadoutSearch = category == null && CatalogView.Visibility == Visibility.Visible ? CaptureCatalog() : null;
                EnterLoadout(loadoutEditor);
            }
            catch (Exception ex)
            {
                WorkbenchDialog.Ask(ex.GetBaseException().Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    internal sealed class Loadout
    {
        public string Name { get; set; }
        public int AvatarId { get; set; }
        public bool IncludeAvatar { get; set; } = true;
        public int Level { get; set; } = 90;
        public int Constellation { get; set; } = 6;
        public int Skill { get; set; } = 10;
        public int WeaponId { get; set; }
        public int WeaponLevel { get; set; } = 90;
        public int Refinement { get; set; } = 5;
        // Embed the selected pieces. Renaming/deleting a preset must not change an existing loadout.
        public List<ArtifactBuild> Pieces { get; set; } = new();

        internal bool Available => GameData.Avatars.Ids.Contains(AvatarId)
            && Level is >= 1 and <= 90 && Constellation is >= 0 and <= 6 && Skill is >= 0 and <= 16
            && (WeaponId == 0 || GameData.Weapons.Ids.Contains(WeaponId))
            && WeaponLevel is >= 1 and <= 90 && Refinement is >= 1 and <= 5
            && Pieces != null && Pieces.All(ValidPiece)
            && Pieces.Select(p => p.Slot).Distinct().Count() == Pieces.Count;

        internal static bool ValidPiece(ArtifactBuild piece) =>
            piece != null && piece.Level is >= 0 and <= 21 && piece.Available;

        // Match the artifact editor when opening a preset saved for a different server version.
        internal static int PieceLevel(ArtifactBuild piece) => Math.Min(20, piece.Level);

        /// <summary>Warn when GC can grant a piece but its final stats are not guaranteed.</summary>
        internal static string DeliveryNote(ArtifactBuild piece)
        {
            int cap = ArtifactBuild.MaxLevel(piece.Stars);
            if (PieceLevel(piece) > cap) return UiText.Builds.LevelCap(cap);
            if (piece.MainId == 0) return null;
            var target = piece.ForDelivery();
            return target.Rolls.Sum(r => (long)r.Count) < target.ItemId % 10 + PieceLevel(target) / 4
                ? UiText.Builds.RandomFill : null;
        }

        internal static string ShenIssue(ArtifactBuild piece, string error)
        {
            if (error == null) return null;
            return piece.Rolls.Any(roll => roll.Id / 100000 != piece.Stars)
                ? UiText.Builds.TierMismatch(piece.Stars) : error;
        }

        internal string[] Commands()
        {
            var result = new List<string>();
            void Add(string command, string args) => result.Add((command + " " + args).Trim());
            if (IncludeAvatar) QuickCommands.Avatar(Add, AvatarId, Level, Constellation, Skill);
            if (WeaponId != 0) QuickCommands.Weapon(Add, WeaponId, 1, WeaponLevel, Refinement);
            foreach (var piece in Pieces) result.Add(PieceCommand(piece.ForDelivery()));
            return result.ToArray();
        }

        internal string[] ShenCommands(uint uid) =>
            ShenCommands(uid, ServerCapabilities.For(ServerFamily.OpenShen), out _);

        internal string[] ShenCommands(uint uid, ServerCapabilities caps, out string error) =>
            ShenCommands(uid, caps, out error, out _);

        /// <summary>Preview and grant the same pieces. Reject the entire selection if any still fail validation.</summary>
        internal string[] ShenCommands(uint uid, ServerCapabilities caps, out string error, out List<ArtifactBuild> delivery)
        {
            delivery = Pieces;
            error = null;
            if (uid == 0 || !caps.NativeOnly) return Array.Empty<string>();
            if (!Available) return Array.Empty<string>();
            if (caps.CustomArtifacts) delivery = Pieces.Select(p => ShenArtifacts.ForLoadout(p, uid)).ToList();
            if (IncludeAvatar && caps.AvatarSkills && Skill is < 0 or > 10)
            {
                error = UiText.Builds.ShenTalentRange;
                return Array.Empty<string>();
            }
            var target = new OperationTarget(ServerFamily.OpenShen, uid, capabilities: caps);
            var result = new List<string>();
            bool Add(GameOperation action)
            {
                var lines = action.Build(target);
                result.AddRange(lines);
                return lines.Length > 0;
            }

            if (IncludeAvatar && !Add(new GameOperation
            {
                Kind = OperationKind.Avatar, Id = AvatarId, Level = Level, Constellation = Constellation,
                Skill = caps.AvatarSkills ? Skill : 0
            })) return Array.Empty<string>();
            if (WeaponId != 0 && !Add(new GameOperation
            {
                Kind = OperationKind.Weapon, Id = WeaponId,
                Level = caps.WeaponUpgrades ? WeaponLevel : 1,
                Refinement = caps.WeaponUpgrades ? Refinement : 1
            }))
            {
                error = UiText.Builds.ShenWeaponInvalid;
                return Array.Empty<string>();
            }
            foreach (var piece in delivery)
            {
                if (!caps.CustomArtifacts)
                {
                    if (!Add(new GameOperation { Kind = OperationKind.Artifact, Id = piece.ItemId }))
                        return Array.Empty<string>();
                    continue;
                }
                var line = ShenArtifacts.Artifact(piece.ForDelivery(), uid, out var problem);
                if (string.IsNullOrEmpty(line))
                {
                    error = piece.PartName + "  ·  " + (ShenIssue(piece, problem) ?? UiText.Builds.BasicUnsupported);
                    return Array.Empty<string>();
                }
                result.Add(line);
            }
            return result.ToArray();
        }

        internal static string PieceCommand(ArtifactBuild piece)
        {
            // Match PageGiveArtifact, including combined substat rolls and the legacy level suffix.
            var args = new List<string> { piece.ItemId.ToString() };
            args.Add("lv" + PieceLevel(piece));
            if (piece.MainId != 0)
            {
                args.Add(piece.MainId.ToString());
                foreach (var group in piece.Rolls.GroupBy(r => r.Id))
                {
                    long count = group.Sum(r => (long)r.Count);
                    args.Add(count == 1 ? group.Key.ToString() : $"{group.Key},{count}");
                }
            }
            return "/give " + string.Join(" ", args);
        }

        internal static List<T> Read<T>(string path)
        {
            if (!File.Exists(path)) return new List<T>();
            return JsonConvert.DeserializeObject<List<T>>(File.ReadAllText(path)) ?? throw new InvalidDataException(path);
        }

        internal static void Save(string path, List<Loadout> list) =>
            SaveText(path, JsonConvert.SerializeObject(list, Formatting.Indented));

        internal static void SaveText(string path, string json)
        {
            Core.Storage.AtomicFile.WriteText(path, json);
        }
    }
}
