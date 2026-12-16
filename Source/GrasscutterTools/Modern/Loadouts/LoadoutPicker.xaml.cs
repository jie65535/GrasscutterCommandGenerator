// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using GrasscutterTools.Game;
using GrasscutterTools.Utils;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class LoadoutPicker : UserControl, IDisposable
    {
        private sealed class Character
        {
            public int Id { get; set; }
            public string State { get; set; }
            public string Name => GameData.Avatars[Id];
            public string IconKey => "Avatar/" + Id;
            public BitmapImage Fallback { get; set; }
            public string Stars => int.TryParse(GameData.AvatarColors[Id], out int stars) && stars is > 0 and <= 5
                ? new string('★', stars) : "";
            public override string ToString() => Name;
        }

        private readonly Character[] entries;
        private int current;
        internal event Action<int> Selected;
        internal event Action Cancelled;

        public void Dispose() => StudioIcon.Detach(this);

        internal LoadoutPicker()
        {
            InitializeComponent();
            StudioIcon.Attach(this);
            Characters.SizeChanged += (_, _) => Characters.Tag = Math.Max(1, Math.Min(5, (int)(Characters.ActualWidth / 242)));
            Heading.Text = UiText.Builds.ChooseACharacter;
            TextField.SetHint(Query, Localization.LocalizationService.WorkbenchText("Filter"));
            NoResults.Text = Localization.LocalizationService.WorkbenchText("NoResults");
            AutomationProperties.SetName(Query, TextField.GetHint(Query));
            AutomationProperties.SetName(Characters, Heading.Text);

            var fallback = BuiltInImages.Catalog("Crown");
            entries = GameData.Avatars.Ids.Select(id => new Character { Id = id, Fallback = fallback }).ToArray();
            Filter();
            Loaded += (_, _) => Query.Focus();
            Query.TextChanged += (_, _) => Filter();
            Resume.Click += (_, _) => Cancelled?.Invoke();
            RowActivation.Bind(Characters, () =>
            {
                if (Characters.SelectedItem is Character item) Accept(item);
            });
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Cancelled?.Invoke();
                else if (e.Key == Key.Enter && Characters.SelectedItem is Character selected && !Resume.IsKeyboardFocused)
                    Accept(selected);
                else if (Query.IsKeyboardFocused && Characters.Items.Count > 0 && e.Key is Key.Up or Key.Down)
                {
                    int next = Characters.SelectedIndex + (e.Key == Key.Up ? -1 : 1);
                    Characters.SelectedIndex = Math.Max(0, Math.Min(next, Characters.Items.Count - 1));
                    Characters.ScrollIntoView(Characters.SelectedItem);
                }
                else return;
                e.Handled = true;
            };
        }

        internal void ShowDrafts(LoadoutStudio editor)
        {
            current = editor?.CharacterId ?? 0;
            Resume.Visibility = current == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (current != 0)
            {
                Resume.Content = new TextBlock
                {
                    Text = "←  " + GameData.Avatars[current],
                    TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = GameData.Avatars[current]
                };
                Resume.ToolTip = UiText.Builds.BackToLoadoutEsc;
            }
            var previous = editor == null ? new HashSet<int>() : new HashSet<int>(editor.DraftIds);
            foreach (var item in entries)
                item.State = item.Id == current ? UiText.Builds.Current
                    : previous.Contains(item.Id) ? UiText.Builds.Draft : null;
            if (Query.Text.Length > 0) Query.Clear();
            else Filter();
        }

        private void Filter()
        {
            var query = Query.Text.Trim().ToLower();
            bool initials = Encoding.Default.CodePage == 936 && query.Any(c => c is >= 'a' and <= 'z');
            var matches = query.Length == 0 ? entries.OrderByDescending(c => c.Id == current)
                    .ThenByDescending(c => c.State != null).ToArray() :
                entries.Where(c => c.Id.ToString().Contains(query) || UIUtil.Contains(c.Name, query, initials))
                    .OrderByDescending(c => c.Id.ToString() == query || string.Equals(c.Name, query, StringComparison.CurrentCultureIgnoreCase))
                    .ToArray();
            Characters.ItemsSource = matches;
            Total.Text = matches.Length + " / " + entries.Length;
            NoResults.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (matches.Length == 0) return;
            Characters.SelectedIndex = 0;
            Characters.ScrollIntoView(matches[0]);
        }

        private void Accept(Character item)
        {
            Selected?.Invoke(item.Id);
        }
    }
}
