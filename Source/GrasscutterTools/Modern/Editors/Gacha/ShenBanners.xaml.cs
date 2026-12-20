// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using GrasscutterTools.Servers;
using GrasscutterTools.Utils;
using Prize = GrasscutterTools.Modern.GachaStudio.Prize;

namespace GrasscutterTools.Modern
{
    internal partial class ShenBanners : UserControl, IDisposable
    {
        private sealed class Row
        {
            internal readonly ShenBanner Banner;
            public string Name { get; }
            public string Caption { get; }
            public string Summary { get; }
            public string IconKey { get; }

            internal Row(ShenBanner banner, GachaStudio.Wish[] wishes)
            {
                Banner = banner;
                var items = Prizes(banner.Five, banner.Four);
                var phases = wishes.Where(w => w.Type == banner.Type &&
                    w.Items.Select(p => p.Id).OrderBy(x => x).SequenceEqual(items.Select(p => p.Id).OrderBy(x => x))).ToArray();
                var match = phases.Length == 1 ? phases[0] : null;
                string kind = banner.Type == 302 ? UiText.Wishes.WeaponEvent : UiText.Wishes.CharacterEvent;
                Caption = $"#{banner.Id}   ·   " + (match?.Caption ?? kind);
                Name = banner.Five.Length == 0 ? kind : Names(items.Where(p => p.Stars == 5));
                Summary = Caption + "  " + Names(items) + "  " + string.Join(" ", items.Select(p => p.Id));
                IconKey = items.FirstOrDefault()?.IconKey ?? "Item/223";
            }
        }

        private static Prize[] Prizes(int[] five, int[] four) => five.Select(i => new Prize(i, 5, 0))
            .Concat(four.Select(i => new Prize(i, 4, 1))).ToArray();
        private static string Names(IEnumerable<Prize> items) =>
            string.Join(" · ", items.Select(p => p.IsUnlisted ? "#" + p.Id : p.Name));

        private readonly ShenClient session;
        private readonly Func<ShenClient> active;
        private readonly ShenScheduleBook book;
        private readonly List<ComboBox> editors = new();
        private ShenBannerPack pack;
        private Row[] rows = Array.Empty<Row>();
        private Row selected;
        private bool disposed, busy, selecting;
        internal bool IsCurrent => !disposed && ReferenceEquals(active(), session);

        internal ShenBanners(ShenClient client, string root, Func<ShenClient> current)
        {
            session = client;
            active = current;
            book = new ShenScheduleBook(session, root);
            InitializeComponent();
            StudioIcon.Attach(this);
            Server.Text = "Open-Shen   ·   " + session.Endpoint.GetLeftPart(UriPartial.Authority) + "   ·   " +
                UiText.Connection.Region + " " + (session.Region.Length == 0 ? UiText.Shen.Default : session.Region);
            Server.ToolTip = Server.Text;
            Folder.Text = UiText.Wishes.PackHint;
            Browse.Content = Choose.Content = UiText.Wishes.SelectPack;
            Reload.Content = UiText.Wishes.ReloadTables;
            Reload.Visibility = session.Capabilities.Features.HasFlag(ShenFeatures.GachaReload) ? Visibility.Visible : Visibility.Collapsed;
            Reload.Click += async (_, _) => await ReloadTables();
            Choose.Click += async (_, _) => { if (pack == null) await Pick(); else { Search.Clear(); Kind.SelectedIndex = 0; } };
            Browse.Click += async (_, _) => await Pick();
            TextField.SetHint(Search, UiText.Wishes.VersionCharacterWeaponOrID);
            TextField.SetHint(End, UiText.Wishes.DefaultUntil(ShenSchedule.EndText(ShenSchedule.DefaultEnd)));
            TextField.SetHint(Schedule, UiText.Wishes.AutoId);
            Kind.ItemsSource = new[] { UiText.Wishes.AllBanners, UiText.Wishes.CharacterEvent, UiText.Wishes.WeaponEvent };
            Kind.SelectedIndex = 0;
            Kind.SelectionChanged += (_, _) => Filter();
            Search.TextChanged += (_, _) => Filter();
            HistoryTitle.Text = UiText.Wishes.LocalHistory;
            History.ToolTip = HistoryTitle.ToolTip = HistoryNote.Text = UiText.Wishes.HistoryHint;
            Banners.SelectionChanged += (_, _) => { if (!selecting && Banners.SelectedItem is Row row) Show(row, null); };
            History.SelectionChanged += (_, _) => { if (!selecting && History.SelectedItem is ShenSchedule entry) Recall(entry); };
            Reset.Content = UiText.Wishes.ResetUp;
            Reset.Click += (_, _) => SlotsFor(selected.Banner.Five, selected.Banner.Four);
            Featured.Text = UiText.Wishes.Featured;
            Artwork.Text = UiText.Wishes.SameArt;
            TimeLabel.Text = UiText.Wishes.LocalEnd;
            Advanced.Header = UiText.Wishes.ScheduleId;
            ReplaceNote.Text = UiText.Wishes.ReplaceSchedule;
            Schedule.TextChanged += (_, _) => UpdateActions();
            Status.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = Status });
            Stop.Content = UiText.Wishes.StopBanner;
            Stop.Click += async (_, _) => await Submit(true);
            Publish.Click += async (_, _) => await Submit(false);
            EmptyNote.Text = UiText.Wishes.PackHint;
            Filter();
            try { book.Read(); }
            catch (Exception)
            {
                Status.Text = UiText.Wishes.HistoryError;
                Surface.IsEnabled = false;
                return;
            }
            RefreshHistory();
            if (!string.IsNullOrWhiteSpace(root))
                Loaded += async (_, _) => { if (pack == null && !busy) await LoadPack(root); };
        }

        private void RefreshHistory()
        {
            History.ItemsSource = book.Items;
            HistoryNote.Visibility = book.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private async Task Pick()
        {
            if (busy) return;
            try
            {
                var path = FolderPicker.Pick(new WindowInteropHelper(Window.GetWindow(this)).Handle,
                    UiText.Wishes.SelectPack, pack?.Folder ?? "");
                if (path != null) await LoadPack(path);
            }
            catch (Exception) { Status.Text = UiText.Wishes.PackError; }
        }

        private void Busy(bool value)
        {
            busy = value;
            Surface.IsEnabled = !busy;
        }

        internal async Task LoadPack(string path)
        {
            if (busy || disposed) return;
            Busy(true);
            Status.Text = UiText.Help.Checking;
            try
            {
                var next = await Task.Run(() => ShenBannerPack.Read(path));
                if (disposed) return;
                var wishes = GachaStudio.ReadWishes();
                var list = next.Banners.OrderByDescending(b => b.Id).Select(b => new Row(b, wishes)).ToArray();
                pack = next;
                rows = list;
                Folder.Text = next.Folder;
                Folder.ToolTip = next.Folder;
                Search.Clear();
                Kind.SelectedIndex = 0;
                Filter();
                Status.Text = next.Skipped == 0 ? "" : UiText.Wishes.Skipped(next.Skipped);
            }
            catch (Exception) { Status.Text = UiText.Wishes.PackError; }
            finally { Busy(false); }
        }

        private void Filter()
        {
            int filter = Kind.SelectedIndex;
            string query = Search.Text.Trim();
            var shown = rows.Where(r => (filter == 0 || (filter == 2) == (r.Banner.Type == 302)) &&
                r.Summary.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0).ToArray();
            selecting = true;
            Banners.ItemsSource = shown;
            selecting = false;
            Show(shown.FirstOrDefault(), null);
            EmptyNote.Text = pack == null ? UiText.Wishes.PackHint : UiText.Wishes.NoMatchingBanners;
            Choose.Content = pack == null ? UiText.Wishes.SelectPack : UiText.Common.ClearFilters;
        }

        private void Recall(ShenSchedule entry)
        {
            var row = rows.FirstOrDefault(r => r.Banner.Id == entry.Banner);
            if (row == null)
            {
                Status.Text = UiText.Wishes.PackHint;
                History.SelectedItem = null;
                return;
            }
            if (!Banners.Items.Contains(row)) { Search.Clear(); Kind.SelectedIndex = 0; }
            Show(row, entry);
        }

        private void Show(Row row, ShenSchedule entry)
        {
            selecting = true;
            selected = row;
            Banners.SelectedItem = row;
            History.SelectedItem = entry;
            selecting = false;
            Details.Visibility = row == null ? Visibility.Collapsed : Visibility.Visible;
            Empty.Visibility = row == null ? Visibility.Visible : Visibility.Collapsed;
            if (row == null) return;
            DetailScroll.ScrollToTop();
            Banners.ScrollIntoView(row);
            Caption.Text = row.Caption;
            Title.Text = row.Name;
            var banner = row.Banner;
            var five = entry?.Five.Length > 0 ? entry.Five : banner.Five;
            var four = entry?.Four.Length > 0 ? entry.Four : banner.Four;
            if (!banner.Accepts(five, four))
            {
                Status.Text = UiText.Wishes.BadUp;
                five = banner.Five;
                four = banner.Four;
            }
            SlotsFor(five, four);
            bool reuse = entry != null && (entry.Unconfirmed || !entry.Removed && entry.End > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            End.Text = reuse && entry.End != ShenSchedule.DefaultEnd ? ShenSchedule.EndText(entry.End) : "";
            Schedule.Text = reuse ? entry.Id.ToString(CultureInfo.InvariantCulture) : "";
            Advanced.IsExpanded = reuse;
            UpdateActions();
        }

        private void UpdateActions()
        {
            bool explicitId = !string.IsNullOrWhiteSpace(Schedule.Text);
            Stop.Visibility = explicitId ? Visibility.Visible : Visibility.Collapsed;
            if (explicitId) Stop.ToolTip = UiText.Wishes.ScheduleId + "   #" + Schedule.Text.Trim();
            Publish.Content = explicitId ? UiText.Wishes.UpdateBanner : UiText.Wishes.StartBanner;
        }

        private void SlotsFor(int[] five, int[] four)
        {
            editors.Clear();
            Slots.Children.Clear();
            var banner = selected.Banner;
            foreach (var prize in Prizes(five, four))
            {
                var options = banner.Pool.Where(i => i.Stars == prize.Stars && i.Id > 0)
                    .Select(i => i.Id).Distinct().Select(id => new Prize(id, prize.Stars, 0)).OrderBy(p => p.Name).ToArray();
                var combo = new ComboBox
                {
                    ItemsSource = options, SelectedValuePath = "Id", SelectedValue = prize.Id,
                    ItemTemplate = (DataTemplate)Resources["Item"], Margin = new Thickness(0, 0, 0, 5),
                    MinHeight = 38, MaxDropDownHeight = 300
                };
                TextSearch.SetTextPath(combo, "Name");
                System.Windows.Automation.AutomationProperties.SetName(combo, UiText.Wishes.Featured + " " + prize.Rank);
                combo.SelectionChanged += (_, _) => ShowChanges();
                editors.Add(combo);
                Slots.Children.Add(combo);
            }
            ShowChanges();
        }

        private int[] Selected(int stars) => editors.Select(c => c.SelectedItem).OfType<Prize>()
            .Where(p => p.Stars == stars).Select(p => p.Id).ToArray();

        private void ShowChanges()
        {
            var banner = selected.Banner;
            bool changed = !banner.Five.SequenceEqual(Selected(5)) || !banner.Four.SequenceEqual(Selected(4));
            Reset.Visibility = Artwork.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
        }

        public void Dispose()
        {
            disposed = true;
            StudioIcon.Detach(this);
        }
    }
}
