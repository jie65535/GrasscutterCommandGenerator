// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Core.Search;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private CatalogIndex searchIndex = CatalogIndex.Basic;
        private Task searchIndexReady = Task.CompletedTask;
        private CancellationTokenSource searchCancellation;

        private void CancelSearchIndex() => searchCancellation?.Cancel();

        private void IndexCatalog()
        {
            CancelSearchIndex();
            searchIndex = CatalogIndex.Basic;
            searchCancellation = new CancellationTokenSource();
            searchIndexReady = PopulateSearchIndexAsync(entries.Select(item => item.Document).ToArray(), searchCancellation);
        }

        private static CatalogIndex BuildSearchIndex(CatalogDocument[] documents, CancellationToken token)
        {
            using var reader = new StreamReader(typeof(Workbench).Assembly.GetManifestResourceStream("GrasscutterTools.Pinyin"));
            ItemMap Names(string kind, string culture) =>
                new(Strings.ResourceManager.GetString(kind, CultureInfo.GetCultureInfo(culture)));
            var names = new Dictionary<string, (ItemMap Chinese, ItemMap English)>();
            foreach (var kind in new[] { "Avatar", "Weapon" })
            {
                token.ThrowIfCancellationRequested();
                names[kind] = (Names(kind, "zh-CN"), Names(kind, "en-US"));
            }
            return CatalogIndex.Build(documents, reader, item =>
            {
                if (!int.TryParse(item.Id, out var id) || !names.TryGetValue(item.Kind, out var pair)) return default;
                var chinese = pair.Chinese[id];
                return (chinese == ItemMap.EmptyName ? null : chinese, pair.English[id]);
            }, token);
        }

        private async Task PopulateSearchIndexAsync(CatalogDocument[] documents, CancellationTokenSource cancellation)
        {
            var token = cancellation.Token;
            try
            {
                var index = await Task.Run(() => BuildSearchIndex(documents, token), token);
                // A language or layout change can retire this workbench after the worker finishes.
                if (token.IsCancellationRequested) return;
                searchIndex = index;
                if (CatalogView.IsVisible && Filter.Text.Length != 0 && (Filter.IsKeyboardFocusWithin || selectedEntry == null))
                    RefreshIndexedResults();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Logger.W(nameof(Workbench), "Could not index search names", ex);
            }
            finally
            {
                if (searchCancellation == cancellation) searchCancellation = null;
                cancellation.Dispose();
            }
        }

        private void RefreshIndexedResults()
        {
            var visit = CaptureCatalog();
            FilterResults(visit.Selection, visit, keepDetails: true);
        }

        private static string AvatarAlias(string query)
        {
            if (query.Length != 8 || !int.TryParse(query, out int id)) return null;
            int local = QuickCommands.AvatarCatalogId(id);
            return local == id ? null : local.ToString(CultureInfo.InvariantCulture);
        }

        private IEnumerable<Entry> Matches(IEnumerable<Entry> source, string query)
        {
            var domains = !query.All(char.IsDigit) && (category == null || (category == nameof(PageScene) && sceneKind == "Dungeon"))
                ? DungeonNames.Find(query) : null;
            return searchIndex.Find(source, entry => entry.Document, query, category == null, domains);
        }

        private void QueueSelection()
        {
            if (!Generate.IsEnabled) return;
            QueueAction(MakeCommand);
        }

        private void QueueAction(Action prepare)
        {
            var commands = form.CollectGenerated(prepare);
            if (commands.Length == 0) return;
            DockBar.AppendDrafts(commands, form.CollectedOrigin);
            Notify(UiText.Catalog.AddedToQueue);
        }

        private void CopySelectedId()
        {
            if (selectedEntry is null or Feature) return;
            try
            {
                Clipboard.SetText(selectedEntry.Id);
                Notify(UiText.Catalog.CopiedID + "   " + selectedEntry.Id);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Notify(UiText.Catalog.ClipboardBusy);
            }
        }

        private void OpenSelectedPage(Entry item)
        {
            if (category != null || item == null) return;
            if (item is Feature feature) { feature.Open(); return; }
            if (item.Page is PageScene) sceneKind = item.Kind;
            if (item.Page is PageGiveWeapon && weaponQuality != item.WeaponQuality) weaponQuality = 0;
            // Preserve the other levels at an entrance when opening one result.
            string query = item.Kind == "Dungeon" && DungeonNames.Find(Filter.Text.Trim())?.Contains(item.Group) == true
                ? Filter.Text : "";
            catalogVisits[item.Page.Name] = (query, 0, null, item);
            if (item.Kind == "Avatar" && int.TryParse(item.Id, out int avatar) && !CatalogTraits.Formal(avatar))
                catalogVisits[item.Page.Name].AvatarFilters = default(AvatarFilters.State).Toggle(AvatarFilters.Kind.Unofficial);
            form.SelectPage(item.Page);
        }

        private bool FocusPageSearch()
        {
            if (IsEditingHotKey || SignIn.IsVisible) return false;
            var target = CatalogView.IsVisible ? Filter : EditorSlot.Content switch
            {
                CommandLibrary library => library.Search,
                TeamStudio teams => teams.SearchBox,
                LoadoutPicker picker => picker.Query,
                LoadoutStudio loadout => loadout.Search,
                WeatherStudio weather => weather.Search,
                LandmarkPage landmarks => landmarks.Search,
                ArtifactStudio artifact => artifact.Filter,
                _ => editor?.SearchField
            };
            if (target is not { IsEnabled: true, IsVisible: true, IsReadOnly: false }) return false;
            target.BringIntoView();
            target.Focus();
            target.SelectAll();
            return true;
        }

        private void WireSearchShortcuts()
        {
            SelectionType.Cursor = Cursors.Hand;
            SelectionType.ToolTip = UiText.Catalog.CopyID + "   Ctrl+C";
            SelectionType.MouseLeftButtonUp += (_, _) => CopySelectedId();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) e.Handled = FocusPageSearch();
            };
            CatalogView.PreviewKeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control || avatarFilters.IsKeyboardFocusWithin) return;
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    if (!e.IsRepeat) QueueSelection();
                }
                else if (e.Key == Key.C && Keyboard.FocusedElement is not TextBox { SelectionLength: > 0 })
                {
                    e.Handled = true;
                    CopySelectedId();
                }
            };
            void Open(object sender, MouseButtonEventArgs e)
            {
                if (category == null && e.ChangedButton == MouseButton.Left &&
                    e.OriginalSource is FrameworkElement { DataContext: Entry item })
                {
                    e.Handled = true;
                    OpenSelectedPage(item);
                }
            }
            Results.PreviewMouseDoubleClick += Open;
            cards.PreviewMouseDoubleClick += Open;
        }
    }
}
