// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        private sealed class Choice
        {
            public int Index { get; set; }
            public string Title { get; set; }
            public override string ToString() => Title;
        }

        // The template's native toggle and PART_Popup own the entire pointer gesture.
        // The model only sees a committed item, never the position in a filtered list.
        private ComboBox Choices(F.ComboBox source)
        {
            var combo = new ComboBox
            {
                MinHeight = 36,
                IsEditable = source.DropDownStyle != F.ComboBoxStyle.DropDownList,
                IsSynchronizedWithCurrentItem = false,
                IsTextSearchEnabled = false
            };
            VirtualizingPanel.SetScrollUnit(combo, ScrollUnit.Pixel);
            TextSearch.SetTextPath(combo, nameof(Choice.Title));
            if (icons.TryGetValue(source, out var resolve)) combo.ItemTemplate = IconRow(resolve, true);
            else combo.DisplayMemberPath = nameof(Choice.Title);

            Choice[] rows = Array.Empty<Choice>();
            string selectedIcon = null;
            bool filtering = false;
            void Read()
            {
                if (combo.IsDropDownOpen) return;
                // Dependent choices (artifact slots and rolls) can change at the
                // same length, and the same slot can now have different artwork.
                bool changed = rows.Length != source.Items.Count;
                for (int i = 0; !changed && i < rows.Length; i++)
                    changed = rows[i].Title != source.GetItemText(source.Items[i]);
                var icon = source.SelectedIndex >= 0 ? resolve?.Invoke(source.SelectedIndex) : null;
                if (changed || icon != selectedIcon)
                {
                    selectedIcon = icon;
                    rows = source.Items.Cast<object>().Select((value, index) =>
                        new Choice { Index = index, Title = source.GetItemText(value) }).ToArray();
                    combo.ItemsSource = rows;
                }
                if (combo.SelectedIndex != source.SelectedIndex) combo.SelectedIndex = source.SelectedIndex;
                if (!combo.IsEditable) combo.ToolTip = source.Text;
                else if (combo.Text != source.Text) combo.Text = source.Text;
            }
            bindings.Add(Read);
            source.SelectedIndexChanged += Schedule;
            detach.Add(() =>
            {
                source.SelectedIndexChanged -= Schedule;
                combo.IsDropDownOpen = false;
            });
            combo.Unloaded += (_, _) => combo.IsDropDownOpen = false;
            combo.IsEnabledChanged += (_, _) => { if (!combo.IsEnabled) combo.IsDropDownOpen = false; };
            combo.SelectionChanged += (_, _) =>
            {
                if (filtering || combo.SelectedItem is not Choice item || source.SelectedIndex == item.Index) return;
                if (item.Index < source.Items.Count && source.GetItemText(source.Items[item.Index]) == item.Title)
                    Change(() => source.SelectedIndex = item.Index);
            };
            if (combo.IsEditable)
                combo.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, e) =>
                {
                    if (filtering || e.OriginalSource is not TextBox { Name: "PART_EditableTextBox" } input) return;
                    if (updating || input.Text == source.Text) return;
                    string text = input.Text;
                    if (combo.SelectedItem is Choice selected && selected.Title == text) return;
                    // Editing a selected value must allow picking that same item again.
                    // Clearing the native selection also resets the caret, so preserve it.
                    int start = input.SelectionStart, length = input.SelectionLength;
                    bool clear = source.SelectedIndex >= 0;
                    ChangeText(() =>
                    {
                        if (clear) source.SelectedIndex = -1;
                        source.Text = text;
                    });
                    if (clear && input.Text == text) input.Select(start, length);
                }), true);

            AttachChoiceSearch(combo, () => rows.Length, item => ((Choice)item).Title,
                value => filtering = value, Read, () => disposed);
            return combo;
        }

        // Filtering can temporarily clear SelectedItem. Both the legacy projection and
        // native WPF pickers must treat that as browsing rather than a committed edit.
        internal static void AttachChoiceSearch(ComboBox combo, Func<int> size, Func<object, string> title,
            Action<bool> setFiltering, Action restore, Func<bool> isDisposed)
        {
            ContentPresenter header = null;
            combo.DropDownOpened += (_, _) =>
            {
                if (size() <= 9 || Motion.Part(combo, "SearchHeader") is not ContentPresenter host) return;
                header = host;
                var hint = Localization.LocalizationService.WorkbenchText("Search");
                var search = new TextBox { MinHeight = 32, Margin = new Thickness(4,4,4,7) };
                TextField.SetHint(search, hint);
                TextField.SetClearable(search, true);
                AutomationProperties.SetName(search, hint);
                var empty = PlayerActions.Help(Localization.LocalizationService.WorkbenchText("NoResults"));
                empty.Visibility = Visibility.Collapsed;
                header.Content = new StackPanel { MinWidth = 206, Children = { search, empty } };
                search.TextChanged += (_, _) =>
                {
                    string query = search.Text.Trim();
                    setFiltering(true);
                    try
                    {
                        combo.Items.Filter = query.Length == 0 ? null : item =>
                            title(item).IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
                        empty.Visibility = combo.HasItems ? Visibility.Collapsed : Visibility.Visible;
                        if (Motion.Part(combo, "DropDownScrollViewer") is ScrollViewer scroll) scroll.ScrollToTop();
                    }
                    finally { setFiltering(false); }
                };
                search.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        e.Handled = true;
                        if (!combo.HasItems) return;
                        if (search.Text.Length > 0) combo.SelectedIndex = 0;
                        combo.IsDropDownOpen = false;
                    }
                };
                // WPF first navigates to the selected row on open. Only take focus
                // while this specific menu is still present.
                combo.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    if (combo.IsDropDownOpen && search.IsVisible) search.Focus();
                }));
            };
            combo.DropDownClosed += (_, _) =>
            {
                if (header != null) header.Content = null;
                header = null;
                if (isDisposed()) return;
                setFiltering(true);
                try
                {
                    if (combo.Items.Filter != null) combo.Items.Filter = null;
                    restore();
                }
                finally { setFiltering(false); }
            };
            combo.PreviewKeyDown += (_, e) =>
            {
                if (!combo.IsDropDownOpen && (e.Key == Key.Down || !combo.IsEditable && e.Key == Key.Space))
                {
                    combo.IsDropDownOpen = true;
                    e.Handled = true;
                }
            };
        }
    }
}
