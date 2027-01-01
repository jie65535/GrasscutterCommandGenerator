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
using GrasscutterTools.Servers;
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
        private bool updating;
        private bool canSave = true;
        private string[] preview = Array.Empty<string>();
        private string None => UiText.Builds.None;
        private string DefaultStatus => autoExecute ? UiText.Builds.EquipAfterGrant : UiText.Builds.DraftsOnlyAfterRunningTheCommandsEquip;
        internal static string Caption => UiText.Builds.CharacterLoadout;
        internal event Action<string[], bool> Prepared;
        private OperationTarget? recipient;
        private bool autoExecute, targetChanged, adjustedDelivery, delivering;
        internal CommandOrigin DeliveryOrigin { get; private set; }
        internal object ShenSession { get; private set; }
        internal uint ShenUid { get; private set; }
        internal ServerCapabilities ShenCapabilities { get; private set; }
        private bool ShenMode => ShenSession != null;
        private bool BasicGear => ShenMode && !ShenCapabilities.AvatarSkills &&
            !ShenCapabilities.WeaponUpgrades && !ShenCapabilities.CustomArtifacts;
        private bool RandomArtifacts => ShenMode && !ShenCapabilities.CustomArtifacts;
        private string DeliveryTarget => ShenMode
            ? (ShenUid == 0 ? UiText.Builds.NoUIDSpecified : "UID " + ShenUid.ToString(CultureInfo.InvariantCulture))
            : recipient is not OperationTarget target ? FormMain.TargetLabel
            : target.PlayerUid > 0 ? $"UID {target.PlayerUid}"
            : target.ConsoleUid.HasValue ? $"UID {target.ConsoleUid}" : null;

        internal bool MatchesDelivery(object session, OperationTarget target, bool execute) =>
            recipient is OperationTarget prior && prior.Family == target.Family &&
            prior.PlayerUid == target.PlayerUid && prior.ConsoleUid == target.ConsoleUid &&
            prior.Capabilities.Features == target.Capabilities.Features && autoExecute == execute &&
            (DeliveryOrigin == null ? session == null : DeliveryOrigin.Matches(session));

        internal void SetDeliveryTarget(object session, OperationTarget target, bool execute)
        {
            execute &= session != null;
            if (closed || MatchesDelivery(session, target, execute)) return;
            bool changed = recipient.HasValue && !MatchesDelivery(session, target, autoExecute);
            recipient = target;
            DeliveryOrigin = CommandOrigin.Bind(session);
            autoExecute = execute;
            targetChanged |= changed;
            bool native = target.Capabilities.NativeOnly;
            SetShenTarget(native ? session : null, native ? target.PlayerUid : 0, native ? target.Capabilities : null);
            if (changed && ReviewView.Visibility == Visibility.Visible) SwitchView(true);
            UpdatePreview();
        }

        internal void SetDelivering(bool active)
        {
            delivering = active;
            if (!closed) Generate.IsEnabled = ready && preview.Length > 0 && !active;
        }

        internal void ReviewChanges()
        {
            targetChanged = true;
            SwitchView(false, true);
            Status.Text = UiText.Builds.TargetOrCommandsChangedReviewAgain;
        }

        internal void SetShenTarget(object session, uint uid, ServerCapabilities? capabilities = null)
        {
            var caps = capabilities ?? ServerCapabilities.For(ServerFamily.OpenShen);
            if (closed || ReferenceEquals(ShenSession, session) && ShenUid == uid &&
                ShenCapabilities.Features == caps.Features) return;
            ShenSession = session;
            ShenUid = uid;
            ShenCapabilities = caps;
            if (ready) RefreshChoices();
            // Keep the saved build and the draft intact. Only the delivery preview changes.
            SkillPanel.IsEnabled = !ShenMode || caps.AvatarSkills;
            SkillLabel.Text = !ShenMode ? T("Skill") :
                T("Skill") + (caps.AvatarSkills ? " (0–10)" : " · " + UiText.Builds.BasicReference);
            Skill.ToolTip = ShenMode && caps.AvatarSkills ? UiText.Builds.ShenTalentRange : null;
            if (Skill.SelectedItem is int skill) SelectSkill(skill);
            BasicWeaponHint.Text = UiText.Builds.BasicWeapon;
            ChooseSet.Text = RandomArtifacts ? UiText.Builds.BasicReference : UiText.Builds.ChooseABuild;
            ArtifactGroup.IsExpanded = false;
            // A different session, even with the same UID, requires a fresh review.
            bool wasReviewing = ReviewView.Visibility == Visibility.Visible;
            SwitchView(wasReviewing || QuickView.Visibility == Visibility.Visible);
            UpdatePreview();
            if (wasReviewing) Status.Text = UiText.Builds.TargetOrCommandsChangedReviewAgain;
        }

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

        internal LoadoutStudio(Loadout start, ShenClient session = null, uint uid = 0)
        {
            initial = start;
            InitializeComponent();
            StudioIcon.Attach(this);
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
            Skill.DropDownClosed += (_, _) =>
            {
                if (ShenMode && ShenCapabilities.AvatarSkills && Skill.Items.Count > 11 &&
                    Skill.SelectedItem is int skill && skill <= 10) SelectSkill(skill);
            };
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
                WorkbenchDialog.Ask(Window.GetWindow(this), ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            InitializeQuick();
            Apply(start);
            foreach (var box in slots.Values)
                box.SelectionChanged += (_, e) =>
                {
                    if (updating) return;
                    if (box.SelectedIndex == 0 && e.RemovedItems.OfType<Option>().FirstOrDefault()?.Piece is ArtifactBuild piece)
                        omitted[piece.Slot] = piece;
                    UpdatePreview();
                };
            foreach (var box in new[] { Weapon, Level, Constellation, Skill, WeaponLevel, Refinement })
                box.SelectionChanged += (_, _) => UpdatePreview();
            Include.Click += (_, _) => UpdatePreview();
            Saved.SelectionChanged += (_, _) =>
            {
                if (updating || Saved.SelectedItem is not Loadout plan) return;
                if (!plan.Available)
                {
                    WorkbenchDialog.Ask(Window.GetWindow(this), UiText.Builds.SomeItemsInThisLoadoutAreUnavailable, Caption);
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
            Clear.Click += (_, _) => TogglePieces(false);
            Save.Click += (_, _) => Persist(false);
            SaveCopy.Content = UiText.Common.SaveAs;
            SaveCopy.Click += (_, _) => Persist(false, copy: true);
            ReviewAllPieces.Content = PiecesLabel.Text;
            ReviewAllPieces.Click += (_, _) =>
            {
                if (ReviewAllPieces.IsChecked == true)
                    lastPieces = Current().Pieces.Concat(omitted.Values).GroupBy(p => p.Slot).Select(g => g.First()).ToList();
                TogglePieces(ReviewAllPieces.IsChecked == true);
            };
            Delete.Click += (_, _) => Persist(true);
            if (session != null) SetShenTarget(session, uid, session.Capabilities);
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
            catch (Exception ex) { WorkbenchDialog.Ask(Window.GetWindow(this), ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Warning); }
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
            // The picker can be reopened before the community files finish loading.
            // InitializeCommunity reads the latest character when those files are ready.
            if (closed || id == initial.AvatarId || !GameData.Avatars.Ids.Contains(id)) return;
            ArtifactGroup.IsExpanded = false;
            List<Loadout> saved;
            try { saved = ReadSaved(); }
            catch (Exception ex)
            {
                WorkbenchDialog.Ask(Window.GetWindow(this), ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Warning);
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
            RefreshSaved(saved, previous, refreshChoices: bundled == null);
            if (ready && bundled != null) RefreshCommunity(draft.Plan?.Name);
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

        private void SelectSkill(int skill)
        {
            // Keep an out-of-range draft visible until its owner explicitly corrects it.
            bool wasUpdating = updating;
            updating = true;
            try
            {
                int max = ShenMode && ShenCapabilities.AvatarSkills ? 10 : 16;
                var levels = Enumerable.Range(0, max + 1);
                Skill.ItemsSource = (skill > max ? levels.Concat(new[] { skill }) : levels).ToArray();
                Skill.SelectedItem = skill;
            }
            finally { updating = wasUpdating; }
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
            SelectSkill(plan.Skill);
            Constellation.SelectedItem = plan.Constellation;
            WeaponLevel.SelectedItem = plan.WeaponLevel;
            Refinement.SelectedItem = plan.Refinement;
            SelectWeapon(plan.WeaponId);
            SetPieces(plan);
            Delete.IsEnabled = canSave && plan != initial;
            updating = false;
            UpdatePreview();
        }

        private void SelectWeapon(int weaponId, bool include = true)
        {
            Search.Clear();
            int type = LoadoutWeapons.Type(initial.AvatarId);
            bool all = type == 0 || (weaponId != 0 && weaponId / 1000 != type);
            AllWeapons.IsChecked = all;
            Weapon.ItemsSource = all ? weapons : weapons.Where(w => w.Id == 0 || w.Id / 1000 == type).ToList();
            lastWeapon = weaponId == 0 ? null : weapons.First(w => w.Id == weaponId);
            Weapon.SelectedItem = include && lastWeapon != null ? lastWeapon : weapons[0];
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
            bool initialWeapon = ShenMode && !ShenCapabilities.WeaponUpgrades;
            WeaponFields.IsEnabled = plan.WeaponId != 0 && !initialWeapon;
            BasicWeaponHint.Visibility = initialWeapon && plan.WeaponId != 0 ? Visibility.Visible : Visibility.Collapsed;
            string problem = null;
            var delivery = plan.Pieces;
            preview = ShenMode ? plan.ShenCommands(ShenUid, ShenCapabilities, out problem, out delivery)
                : plan.Commands().Select(command => recipient?.WithTarget(command) ?? FormMain.WithTarget(command)).ToArray();
            int adjusted = delivery.Except(plan.Pieces).Count();
            int unavailable = ShenMode && problem != null ? delivery.Count(p => PieceIssue(p) != null) : 0;
            SkipIncompatible.Visibility = unavailable > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (unavailable > 0) SkipIncompatible.Content = UiText.Builds.UncheckPieces(unavailable);
            if (unavailable > 1) problem = UiText.Builds.SeveralIncompatible(unavailable);
            string hint = problem ?? DeliveryHint(plan, adjusted);
            adjustedDelivery = !string.IsNullOrEmpty(hint);
            BasicHint.Text = hint;
            BasicHint.Visibility = BasicHint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            Preview.Text = string.Join(Environment.NewLine, preview);
            var summary = LoadoutStats.Summary(delivery);
            Summary.Text = summary;
            Summary.ToolTip = summary.Length == 0 ? null : LoadoutStats.Summary(delivery, true);
            ShareBuild.IsEnabled = plan.Pieces.Count == 5 && plan.Pieces.All(p => p.MainId != 0 && p.Level == 20);
            PiecesHint.Visibility = plan.Pieces.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            PreviewLabel.Text = UiText.Builds.CommandPreview + "   ·   " + preview.Length;
            Queue.Content = UiText.Common.AddToQueue + "   (" + preview.Length + ")";
            Queue.IsEnabled = preview.Length != 0;
            Save.IsEnabled = canSave && (ShenMode ? plan.IncludeAvatar || plan.WeaponId != 0 || plan.Pieces.Count != 0 : Queue.IsEnabled);
            UpdateQuick(plan, delivery, adjusted);
        }

        private string DeliveryHint(Loadout plan, int adjusted)
        {
            if (!ShenMode) return FirstIssue(plan.Pieces) ?? "";
            if (BasicGear) return UiText.Builds.BasicSetup;
            var limits = new List<string>();
            if (plan.IncludeAvatar && !ShenCapabilities.AvatarSkills) limits.Add(UiText.Builds.BasicNoTalents);
            if (plan.WeaponId != 0 && !ShenCapabilities.WeaponUpgrades) limits.Add(UiText.Builds.BasicWeapon);
            if (plan.Pieces.Count != 0 && RandomArtifacts) limits.Add(UiText.Builds.BasicArtifacts);
            if (adjusted > 0) limits.Add(UiText.Builds.ShenFitted(adjusted) + "   ·   " + UiText.Builds.ShenFitNote);
            return limits.Count == 0 ? "" : "Open-Shen   ·   " + string.Join("   ·   ", limits);
        }

        private static List<Loadout> ReadSaved()
        {
            var list = Loadout.Read<Loadout>(Path);
            if (list.Any(p => p == null || string.IsNullOrWhiteSpace(p.Name))) throw new InvalidDataException(Path);
            return list;
        }

        private void RefreshSaved(List<Loadout> list, Loadout selected, bool refreshChoices = true)
        {
            initial.Name = UiText.Builds.NewLoadout;
            updating = true;
            Saved.ItemsSource = new[] { initial }.Concat(list.Where(p => p.AvatarId == initial.AvatarId)).ToArray();
            Saved.SelectedItem = selected ?? initial;
            updating = false;
            if (ready && refreshChoices) RefreshChoices();
        }

        internal static string CopyName(string source, IEnumerable<string> names)
        {
            var taken = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            for (int n = 1; ; n++)
            {
                var suffix = " · " + UiText.Play.DraftCopy + (n == 1 ? "" : " " + n);
                var name = source.Substring(0, Math.Min(source.Length, 90 - suffix.Length)) + suffix;
                if (!taken.Contains(name)) return name;
            }
        }

        private void Persist(bool delete, bool copy = false)
        {
            try
            {
                var item = delete ? (Loadout)Saved.SelectedItem : Current();
                if (!copy && string.IsNullOrWhiteSpace(item.Name)) { PlanName.Focus(); return; }
                var list = ReadSaved();
                if (copy)
                    item.Name = CopyName(string.IsNullOrWhiteSpace(item.Name) ? AvatarName.Text : item.Name,
                        list.Where(p => p.AvatarId == item.AvatarId).Select(p => p.Name));
                var existing = list.FirstOrDefault(p => p.AvatarId == item.AvatarId && string.Equals(p.Name, item.Name, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    string prompt = delete ? Strings.AskConfirmDeletion :
                        UiText.Builds.ReplaceThisLoadout;
                    if (WorkbenchDialog.Ask(Window.GetWindow(this), prompt + "\n" + item.Name, Caption, MessageBoxButton.YesNo,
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
                    if (copy)
                    {
                        PlanName.Text = item.Name;
                        PlanName.Focus();
                        PlanName.SelectAll();
                    }
                    Status.Text = "✓  " + item.Name + "   ·   " + UiText.Common.Saved;
                }
            }
            catch (Exception ex)
            {
                WorkbenchDialog.Ask(Window.GetWindow(this), ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void Dispose()
        {
            closed = true;
            StudioIcon.Detach(this);
        }
    }
}
