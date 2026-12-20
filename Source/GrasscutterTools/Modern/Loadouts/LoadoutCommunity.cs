// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using GrasscutterTools.Utils;
using Microsoft.Win32;

namespace GrasscutterTools.Modern
{
    internal partial class LoadoutStudio
    {
        private bool closed;
        private CommunityBuilds bundled, updates = new(), imports = new();
        private string CommunityLabel => UiText.Builds.Community;
        private string Unavailable => UiText.Builds.NoUsableFivePieceBuildsCheckCharacter;

        private async void InitializeCommunity()
        {
            CommunityTitle.Text = CommunityLabel;
            ApplyBuild.Content = UiText.Builds.Apply;
            ApplyBuild.ToolTip = UiText.Builds.ApplyCommunityGear;
            ImportBuilds.Content = UiText.Common.Import;
            ShareBuild.Content = UiText.Common.Export;
            FetchBuilds.Content = UiText.Common.Update;
            FetchBuilds.ToolTip = "GitHub  ·  kaedari1/CharacterBuilderUpdate";
            ImportBuilds.ToolTip = "CharacterBuilder  ·  builds.json  /  *_Artifacts.txt";
            ShareBuild.ToolTip = UiText.Builds.ExportFive20ArtifactsWithMainStats;
            System.Windows.Controls.ToolTipService.SetShowOnDisabled(ShareBuild, true);
            PluginCopy.ToolTip = UiText.Builds.CopyTheCommandForTheActiveCharacter;
            PluginCopy.Click += (_, _) =>
            {
                if (Community.SelectedItem is not CommunityBuilds.Set set) return;
                try
                {
                    Clipboard.SetText("/build " + set.Name);
                    Status.Text = "✓  /build " + set.Name + "   ·   " + PluginCopy.ToolTip;
                }
                catch (System.Runtime.InteropServices.ExternalException ex) { ShowCommunityError(ex); }
            };
            ApplyBuild.Click += (_, _) => ApplyCommunity();
            ShareBuild.Click += (_, _) => ExportCommunity();
            ImportBuilds.Click += (_, _) => ImportCommunity(false);
            FetchBuilds.Click += (_, _) => ImportCommunity(true);
            Community.SelectionChanged += (_, _) =>
            {
                if (Community.SelectedItem is CommunityBuilds.Set set)
                    Community.ToolTip = LoadoutStats.Summary(set.Pieces, true);
            };
            ImportBuilds.IsEnabled = FetchBuilds.IsEnabled = false;
            try
            {
                bundled = await CommunityBuilds.Bundled.Value;
                updates = await ReadOptional(CommunityBuilds.UpdatesPath);
                imports = await ReadOptional(CommunityBuilds.LocalPath);
                if (closed) return;
                RefreshCommunity();
                ImportBuilds.IsEnabled = FetchBuilds.IsEnabled = true;
            }
            catch (Exception ex)
            {
                RefreshChoices();
                ShowCommunityError(ex);
            }
            finally { FinishLoading(); }
        }

        private async Task<CommunityBuilds> ReadOptional(string path)
        {
            if (File.Exists(path))
            {
                try { return await Task.Run(() => CommunityBuilds.Read(path)); }
                catch (Exception ex) { ShowCommunityError(ex); }
            }
            return new CommunityBuilds();
        }

        private void ShowCommunityError(Exception ex)
        {
            Logger.W(nameof(LoadoutStudio), "CharacterBuilder", ex);
            if (closed) return;
            Status.Text = CommunityLabel + "  ·  " + ex.GetBaseException().Message;
            Status.ToolTip = Status.Text;
        }

        private void RefreshCommunity(string select = null)
        {
            var library = CommunityBuilds.Merge(bundled, updates, imports);
            var sets = library.Sets.Where(s => s.Avatar == initial.AvatarId).ToArray();
            CommunityTitle.Text = CommunityLabel + "   ·   " + sets.Length;
            CommunityTitle.ToolTip = "CharacterBuilder  ·  " + library.Sets.Count;
            PluginCopy.IsEnabled = ApplyBuild.IsEnabled = Community.IsEnabled = sets.Length != 0;
            Community.ItemsSource = sets;
            Community.SelectedItem = sets.FirstOrDefault(s => s.Name == select) ?? sets.FirstOrDefault();
            if (sets.Length == 0)
            {
                Community.ItemsSource = new[] { UiText.Builds.NoBuildsYetImportBuildsJson };
                Community.SelectedIndex = 0;
            }
            RefreshChoices();
        }

        private void ApplyCommunity()
        {
            if (Community.SelectedItem is not CommunityBuilds.Set set) return;
            updating = true;
            try
            {
                Saved.SelectedItem = initial;
                Delete.IsEnabled = false;
                PlanName.Text = set.Name;
                if (set.Weapon != 0)
                {
                    // No suggested weapon at first entry is different from a player unchecking it.
                    bool include = lastWeapon == null || GiveWeapon.IsChecked == true;
                    SelectWeapon(set.Weapon, include);
                }

                // Carry the selection by slot. Both the review rows and the quick restore
                // button must point at the new pieces, including when the whole set is off.
                var included = set.Pieces.Where(p => !omitted.ContainsKey(p.Slot)).ToList();
                omitted.Clear();
                foreach (var piece in set.Pieces.Except(included)) omitted[piece.Slot] = piece;
                if (included.Count == 0) lastPieces = set.Pieces;
                SetPieces(new Loadout { Pieces = included });
            }
            finally { updating = false; }
            UpdatePreview();
        }

        private async void ImportCommunity(bool online)
        {
            string path = null;
            var owner = Window.GetWindow(this);
            if (!online)
            {
                var dialog = new OpenFileDialog { Filter = "CharacterBuilder / Artifacts (*.json, *.txt)|*.json;*.txt" };
                if (dialog.ShowDialog(owner) != true) return;
                path = dialog.FileName;
            }
            FetchBuilds.IsEnabled = ImportBuilds.IsEnabled = false;
            Status.Text = online ? "GitHub  ·  CharacterBuilderUpdate …" : System.IO.Path.GetFileName(path) + " …";
            try
            {
                var data = online ? await CommunityBuilds.Download() : await Task.Run(() => CommunityBuilds.Read(path));
                if (closed) return;
                if (data.Sets.Count == 0) throw new InvalidDataException(Unavailable);
                string counts = UiText.Builds.UsableBuildsSkipped(data.Sets.Count, data.Skipped.Count);
                string prompt = online
                    ? UiText.Builds.UpdateCommunityBuildsImportsAndPersonalLoadouts
                    : UiText.Builds.ImportAndReplaceMatchingCommunityBuildsPersonal;
                var skipped = string.Join("\n", data.Skipped.Take(5).Select(s => s.Substring(0, Math.Min(90, s.Length))));
                if (WorkbenchDialog.Ask(owner, counts + "\n" + skipped + "\n" + prompt, CommunityLabel,
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    Status.Text = DefaultStatus;
                    return;
                }
                var target = online ? CommunityBuilds.UpdatesPath : CommunityBuilds.LocalPath;
                var saved = await Task.Run(() =>
                {
                    var output = data;
                    if (!online && File.Exists(target))
                    {
                        var existing = CommunityBuilds.Read(target);
                        if (existing.Skipped.Count != 0) throw new InvalidDataException(target);
                        output = CommunityBuilds.Merge(existing, data);
                    }
                    output.Save(target);
                    return output;
                });
                if (closed) return;
                if (online) updates = saved;
                else imports = saved;
                RefreshCommunity(data.Sets.FirstOrDefault(s => s.Avatar == initial.AvatarId)?.Name);
                Status.Text = counts;
            }
            catch (Exception ex) { ShowCommunityError(ex); }
            finally { if (!closed) FetchBuilds.IsEnabled = ImportBuilds.IsEnabled = true; }
        }

        private void ExportCommunity()
        {
            try
            {
                var plan = Current();
                var name = new string(plan.Name.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray()).Trim('_');
                if (name.Length == 0) name = "build";
                var json = CommunityBuilds.Export(plan, name);
                var dialog = new SaveFileDialog
                {
                    FileName = CommunityBuilds.AvatarKey(plan.AvatarId) + "-" + name + ".json",
                    Filter = "CharacterBuilder / Artifacts (*.json, *.txt)|*.json;*.txt", OverwritePrompt = true
                };
                if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
                Loadout.SaveText(dialog.FileName, json);
                Status.Text = "✓  " + System.IO.Path.GetFileName(dialog.FileName);
            }
            catch (Exception ex) { ShowCommunityError(ex); }
        }
    }
}
