// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using GrasscutterTools.Forms;
using GrasscutterTools.Game;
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
                loadoutPicker = new LoadoutPicker();
                loadoutPicker.Selected += SelectLoadoutCharacter;
                loadoutPicker.Cancelled += GoBack;
            }
            loadoutPicker.ShowDrafts(loadoutEditor);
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

        private void ShowLoadout(Loadout start)
        {
            try
            {
                if (loadoutEditor == null)
                {
                    loadoutEditor = new LoadoutStudio(start);
                    loadoutEditor.ChooseCharacter += PickLoadoutCharacter;
                    loadoutEditor.Prepared += (commands, fill) =>
                    {
                        var source = CommandOrigin.Generated(CurrentSession is ShenClient ? null : CurrentSession, commands);
                        if (fill)
                        {
                            form.FillLoadout(string.Join(" | ", commands), source);
                            DockBar.Prepared();
                        }
                        else DockBar.AppendDrafts(commands, source);
                    };
                }
                else loadoutEditor.SwitchCharacter(start.AvatarId, start);
                EnterLoadout(loadoutEditor);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.GetBaseException().Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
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

        internal string[] Commands()
        {
            var result = new List<string>();
            void Add(string command, string args) => result.Add((command + " " + args).Trim());
            if (IncludeAvatar) QuickCommands.Avatar(Add, AvatarId, Level, Constellation, Skill);
            if (WeaponId != 0) QuickCommands.Weapon(Add, WeaponId, 1, WeaponLevel, Refinement);
            foreach (var piece in Pieces) result.Add(PieceCommand(piece));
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
