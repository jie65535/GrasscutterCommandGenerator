// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrasscutterTools.Forms;
using GrasscutterTools.Game;
using GrasscutterTools.Utils;
using Newtonsoft.Json;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class LoadoutStudio : UserControl, IDisposable
    {
        private static readonly string Path = Common.GetAppDataFile("Loadouts.json");
        private static readonly int[] SlotOrder = { 4, 2, 5, 1, 3 };
        private readonly Dictionary<int, ComboBox> slots = new();
        private readonly List<Option> weapons = new();
        private readonly List<ArtifactBuild> presets = new();
        private Loadout initial;
        private readonly Dictionary<int, (Loadout Plan, Option Weapon, List<ArtifactBuild> Pieces, string SavedName, ArtifactBuild[] Omitted)> drafts = new();
        internal int CharacterId => initial.AvatarId;
        internal IEnumerable<int> DraftIds => drafts.Keys;
        private bool updating;
        private bool canSave = true;
        private string[] preview = Array.Empty<string>();
        private string None => UiText.Builds.None;
        private string DefaultStatus => UiText.Builds.DraftsOnlyAfterRunningTheCommandsEquip;
        internal static string Caption => UiText.Builds.CharacterLoadout;
        internal event Action<string[], bool> Prepared;
        internal event Action ChooseCharacter;
        private static string T(string key) => Localization.LocalizationService.WorkbenchText(key);

        private sealed class Option
        {
            public int Id { get; set; }
            public string IconKey { get; set; }
            public string Text { get; set; }
            public string Hint => Piece == null ? Text : LoadoutStats.Detail(Piece);
            public ImageSource Fallback { get; set; }
            public ArtifactBuild Piece { get; set; }
        }

        internal LoadoutStudio(Loadout start)
        {
            initial = start;
            InitializeComponent();
            StudioIcon.Attach(this);
            ChangeAvatar.Content = UiText.Builds.ChangeCharacter;
            ChangeAvatar.Click += (_, _) => ChooseCharacter?.Invoke();
            DisplayAvatar();
            Include.Content = UiText.Builds.IncludeCharacter;
            LevelLabel.Text = WeaponLevelLabel.Text = T("Level");
            ConstLabel.Text = T("Constellation");
            SkillLabel.Text = T("Skill");
            RefineLabel.Text = T("Refine");
            WeaponLabel.Text = Strings.PageGiveWeaponTitle;
            TextField.SetHint(Search, T("Filter"));
            PiecesLabel.Text = UiText.Builds.ArtifactPresets;
            Clear.Content = T("Clear");
            Save.Content = UiText.Builds.SaveLoadout;
            Delete.Content = UiText.Common.Delete;
            PlanName.ToolTip = UiText.Builds.RenameToSaveACopy;
            AutomationProperties.SetName(PlanName, Caption);
            Level.ItemsSource = WeaponLevel.ItemsSource = Enumerable.Range(1, 90).ToArray();
            Constellation.ItemsSource = Enumerable.Range(0, 7).ToArray();
            Skill.ItemsSource = Enumerable.Range(0, 17).ToArray();
            Refinement.ItemsSource = Enumerable.Range(1, 5).ToArray();

            weapons.Add(new Option { Text = None });
            foreach (int id in GameData.Weapons.Ids)
                weapons.Add(new Option { Id = id, Text = GameData.Weapons[id] + "   ·   " + id, IconKey = "Weapon/" + id });

            var recommended = LoadoutWeapons.Suggested(start.AvatarId);
            if (start.WeaponId == 0 && weapons.Any(w => w.Id == recommended)) start.WeaponId = recommended;
            AllWeapons.Content = UiText.Builds.AllTypes;
            AllWeapons.Click += (_, _) => FilterWeapons();
            InitializePieces();
            try { RefreshSaved(ReadSaved(), null); }
            catch (Exception ex)
            {
                canSave = false;
                MessageBox.Show(ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            InitializeQuick();
            Apply(start);
            foreach (var box in slots.Values.Concat(new[] { Weapon, Level, Constellation, Skill, WeaponLevel, Refinement }))
                box.SelectionChanged += (_, _) => UpdatePreview();
            Include.Click += (_, _) => UpdatePreview();
            Saved.SelectionChanged += (_, _) =>
            {
                if (updating || Saved.SelectedItem is not Loadout plan) return;
                if (!plan.Available)
                {
                    MessageBox.Show(Window.GetWindow(this), UiText.Builds.SomeItemsInThisLoadoutAreUnavailable, Caption);
                    updating = true;
                    Saved.SelectedItem = initial;
                    updating = false;
                    Delete.IsEnabled = false;
                    return;
                }
                Apply(plan);
            };
            Search.TextChanged += (_, _) => FilterWeapons();
            Search.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { Weapon.Focus(); Weapon.IsDropDownOpen = true; e.Handled = true; }
                else if (e.Key == Key.Escape && Search.Text.Length != 0) { Search.Clear(); e.Handled = true; }
            };
            Clear.Click += (_, _) =>
            {
                omitted.Clear();
                updating = true;
                foreach (var box in slots.Values) box.SelectedIndex = 0;
                updating = false;
                UpdatePreview();
            };
            Save.Click += (_, _) => Persist(false);
            Delete.Click += (_, _) => Persist(true);
            InitializeCommunity();
        }

        private void InitializePieces()
        {
            int unavailable = 0;
            try
            {
                foreach (var piece in Loadout.Read<ArtifactBuild>(Common.GetAppDataFile("ArtifactBuilds.json")))
                {
                    if (Loadout.ValidPiece(piece)) presets.Add(piece);
                    else unavailable++;
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Warning); }
            PiecesHint.Text = UiText.Builds.SavePresetsOnTheArtifactsPagePick;
            if (unavailable != 0)
                PiecesHint.Text += "  ·  " + UiText.Builds.Unavailable + " " + unavailable;
            var names = Strings.ArtifactPartLabels.Split(',');
            foreach (int slot in SlotOrder)
            {
                var panel = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
                var slotLabel = new TextBlock
                {
                    Text = names[slot - 1], Width = 109, TextWrapping = TextWrapping.Wrap,
                    FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0)
                };
                slotLabel.SetResourceReference(ForegroundProperty, "Subtle");
                var fallback = BuiltInImages.Artifact(slot);
                var combo = new ComboBox { ItemTemplate = (DataTemplate)Resources["Option"], Height = 42, Tag = fallback };
                TextSearch.SetTextPath(combo, "Text");
                AutomationProperties.SetName(combo, slotLabel.Text);
                panel.Children.Add(slotLabel);
                panel.Children.Add(combo);
                Slots.Children.Add(panel);
                slots.Add(slot, combo);
            }
        }

        private void DisplayAvatar()
        {
            int id = initial.AvatarId;
            QuickPortrait.IconKey = Portrait.IconKey = "Avatar/" + id;
            QuickName.Text = AvatarName.Text = GameData.Avatars[id];
            AvatarDetail.Text = $"ID {id}";
            AllWeapons.Visibility = LoadoutWeapons.Type(id) == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        internal void SwitchCharacter(int id, Loadout start = null)
        {
            if (!ready || closed || id == initial.AvatarId || !GameData.Avatars.Ids.Contains(id)) return;
            List<Loadout> saved;
            try { saved = ReadSaved(); }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string savedName = Saved.SelectedItem == initial ? null : (Saved.SelectedItem as Loadout)?.Name;
            drafts[initial.AvatarId] = (Current(), lastWeapon, lastPieces, savedName, omitted.Values.ToArray());
            // Never carry a character grant or a manual equipment selection to a new character.
            initial = start ?? new Loadout { AvatarId = id, IncludeAvatar = false };
            if (initial.WeaponId == 0) initial.WeaponId = LoadoutWeapons.Suggested(id);
            bool returning = drafts.TryGetValue(id, out var draft);
            DisplayAvatar();
            var previous = saved.FirstOrDefault(p => p.AvatarId == id && p.Name == draft.SavedName);
            RefreshSaved(saved, previous);
            if (bundled != null) RefreshCommunity(draft.Plan?.Name);
            Apply(draft.Plan ?? initial);
            if (returning)
            {
                lastWeapon = draft.Weapon;
                lastPieces = draft.Pieces;
                foreach (var piece in draft.Omitted) omitted[piece.Slot] = piece;
                UpdatePreview();
            }
            Delete.IsEnabled = canSave && previous != null;
            if (!returning && Choices.Items.Count > 0 && ((Choice)Choices.Items[0]).Set != null)
                Choices.SelectedIndex = 0;
            if (Choices.Items.Count > 0) Choices.ScrollIntoView(Choices.SelectedItem ?? Choices.Items[0]);
            QuickScroll.ScrollToTop();
            CharacterScroll.ScrollToTop();
            ArtifactsScroll.ScrollToTop();
            ReviewScroll.ScrollToTop();
        }

        private void Apply(Loadout plan)
        {
            updating = true;
            omitted.Clear();
            lastWeapon = null;
            lastPieces = null;
            PlanName.Text = plan == initial ? AvatarName.Text + " · " + Caption : plan.Name;
            Include.IsChecked = plan.IncludeAvatar;
            Level.SelectedItem = plan.Level;
            Skill.SelectedItem = plan.Skill;
            Constellation.SelectedItem = plan.Constellation;
            WeaponLevel.SelectedItem = plan.WeaponLevel;
            Refinement.SelectedItem = plan.Refinement;
            Search.Clear();
            int type = LoadoutWeapons.Type(plan.AvatarId);
            bool all = type == 0 || (plan.WeaponId != 0 && plan.WeaponId / 1000 != type);
            AllWeapons.IsChecked = all;
            Weapon.ItemsSource = all ? weapons : weapons.Where(w => w.Id == 0 || w.Id / 1000 == type).ToList();
            Weapon.SelectedItem = weapons.First(w => w.Id == plan.WeaponId);
            SetPieces(plan);
            Delete.IsEnabled = canSave && plan != initial;
            updating = false;
            UpdatePreview();
        }

        private void SetPieces(Loadout plan)
        {
            foreach (var row in slots)
            {
                var fallback = (ImageSource)row.Value.Tag;
                var options = new List<Option> { new() { Text = None, Fallback = fallback } };
                var selected = plan.Pieces.FirstOrDefault(p => p.Slot == row.Key);
                if (selected != null) options.Add(PieceOption(selected, fallback));
                foreach (var preset in presets.Where(p => p.Slot == row.Key))
                {
                    if (selected != null && JsonConvert.SerializeObject(selected) == JsonConvert.SerializeObject(preset)) continue;
                    options.Add(PieceOption(preset, fallback));
                }
                row.Value.ItemsSource = options;
                row.Value.SelectedIndex = selected == null ? 0 : 1;
                row.Value.IsEnabled = options.Count > 1;
            }
        }

        private static Option PieceOption(ArtifactBuild piece, ImageSource fallback) => new()
        {
            Text = (piece.SourceId != 0 ? GameData.ArtifactMainAttribution[piece.MainId].Trim() : piece.Name)
                + $"   ·   {piece.PartName}  ★{piece.Stars}  lv{Loadout.PieceLevel(piece)}",
            IconKey = "Artifact/" + piece.ItemId, Piece = piece, Fallback = fallback
        };

        private void FilterWeapons()
        {
            if (updating) return;
            var selected = (Option)Weapon.SelectedItem;
            string query = Search.Text.Trim().ToLower();
            int type = LoadoutWeapons.Type(initial.AvatarId);
            var filtered = weapons.Where(w => w.Id == 0 || w == selected ||
                ((type == 0 || AllWeapons.IsChecked == true || w.Id / 1000 == type) &&
                 (query.Length == 0 || UIUtil.Contains(w.Text, query, Encoding.Default.CodePage == 936)))).ToList();
            updating = true;
            Weapon.ItemsSource = filtered;
            Weapon.SelectedItem = selected;
            updating = false;
            Search.ToolTip = query.Length == 0 ? null : filtered.Count == 1 ? T("NoResults") :
                UiText.Builds.EnterToChoose;
        }

        private Loadout Current() => new()
        {
            Name = PlanName.Text.Trim(), AvatarId = initial.AvatarId, IncludeAvatar = Include.IsChecked == true,
            Level = (int)Level.SelectedItem, Constellation = (int)Constellation.SelectedItem, Skill = (int)Skill.SelectedItem,
            WeaponId = ((Option)Weapon.SelectedItem).Id, WeaponLevel = (int)WeaponLevel.SelectedItem,
            Refinement = (int)Refinement.SelectedItem,
            Pieces = SlotOrder.Select(slot => ((Option)slots[slot].SelectedItem).Piece).Where(p => p != null).Select(p => p.Copy()).ToList()
        };

        private void UpdatePreview()
        {
            if (updating) return;
            var plan = Current();
            AvatarFields.IsEnabled = plan.IncludeAvatar;
            WeaponFields.IsEnabled = plan.WeaponId != 0;
            preview = plan.Commands().Select(FormMain.WithTarget).ToArray();
            Preview.Text = string.Join(Environment.NewLine, preview);
            var summary = LoadoutStats.Summary(plan.Pieces);
            Summary.Text = summary;
            Summary.ToolTip = summary.Length == 0 ? null : LoadoutStats.Summary(plan.Pieces, true);
            ShareBuild.IsEnabled = plan.Pieces.Count == 5 && plan.Pieces.All(p => p.MainId != 0 && p.Level == 20);
            PiecesHint.Visibility = plan.Pieces.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            PreviewLabel.Text = UiText.Builds.CommandPreview + "   ·   " + preview.Length;
            Queue.Content = UiText.Common.AddToQueue + "   (" + preview.Length + ")";
            Queue.IsEnabled = preview.Length != 0;
            Save.IsEnabled = canSave && Queue.IsEnabled;
            UpdateQuick(plan);
        }

        private static List<Loadout> ReadSaved()
        {
            var list = Loadout.Read<Loadout>(Path);
            if (list.Any(p => p == null || string.IsNullOrWhiteSpace(p.Name))) throw new InvalidDataException(Path);
            return list;
        }

        private void RefreshSaved(List<Loadout> list, Loadout selected)
        {
            initial.Name = UiText.Builds.NewLoadout;
            updating = true;
            Saved.ItemsSource = new[] { initial }.Concat(list.Where(p => p.AvatarId == initial.AvatarId)).ToArray();
            Saved.SelectedItem = selected ?? initial;
            updating = false;
            if (ready) RefreshChoices();
        }

        private void Persist(bool delete)
        {
            try
            {
                var item = delete ? (Loadout)Saved.SelectedItem : Current();
                if (string.IsNullOrWhiteSpace(item.Name)) { PlanName.Focus(); return; }
                var list = ReadSaved();
                var existing = list.FirstOrDefault(p => p.AvatarId == item.AvatarId && string.Equals(p.Name, item.Name, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    string prompt = delete ? Strings.AskConfirmDeletion :
                        UiText.Builds.ReplaceThisLoadout;
                    if (MessageBox.Show(Window.GetWindow(this), prompt + "\n" + item.Name, Caption, MessageBoxButton.YesNo,
                        MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    list.Remove(existing);
                }
                if (!delete) list.Insert(0, item);
                Loadout.Save(Path, list);
                RefreshSaved(list, delete ? null : item);
                if (delete) Apply(initial);
                else
                {
                    Delete.IsEnabled = true;
                    Status.Text = "✓  " + item.Name + "   ·   " + UiText.Common.Saved;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void Dispose()
        {
            closed = true;
            StudioIcon.Detach(this);
        }
    }
}
