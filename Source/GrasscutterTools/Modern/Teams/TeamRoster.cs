// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrasscutterTools.Core.Teams;
using GrasscutterTools.Game;
using GrasscutterTools.Utils;
using T = GrasscutterTools.UiText.Teams;

namespace GrasscutterTools.Modern
{
    internal sealed partial class TeamStudio
    {
        private void ResizeCards() => Cards.Height = Math.Max(103, Math.Min(184, ActualHeight * .32));

        private void DrawRoster()
        {
            Cards.Children.Clear();
            Cards.Columns = draft.Members.Count == 0 ? 1 : Math.Max(4, draft.Members.Count);
            ResizeCards();
            for (int i = 0; i < draft.Members.Count; i++)
                Cards.Children.Add(Member(i));
            if (draft.Members.Count < 4)
            {
                var add = new Button
                {
                    Padding = new Thickness(0), Margin = new Thickness(3),
                    Content = new TextBlock { Text = "＋\n" + T.Add, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                        TextAlignment = TextAlignment.Center, LineHeight = 22 }
                };
                add.SetResourceReference(BorderBrushProperty, "Line");
                add.SetResourceReference(BackgroundProperty, "Paper");
                AutomationProperties.SetName(add, T.Add);
                add.Click += (_, _) => Pick(draft.Members.Count);
                Cards.Children.Add(add);
                while (Cards.Children.Count < Cards.Columns)
                {
                    var blank = new Border { CornerRadius = new CornerRadius(10), Margin = new Thickness(3) };
                    blank.SetResourceReference(Border.BackgroundProperty, "Paper");
                    Cards.Children.Add(blank);
                }
            }
            Suggestions.Children.Clear();
            Suggestions.Visibility = Visibility.Collapsed;
            if (draft.Members.Count != 4) return;
            var others = draft.Members.Where(id => id != Current).ToArray();
            var swaps = TeamStore.Recommended.Where(t => others.All(t.Contains)).SelectMany(t => t)
                .Where(id => !draft.Members.Contains(id)).Distinct().ToArray();
            if (swaps.Length == 0) return;
            Suggestions.Visibility = Visibility.Visible;
            Suggestions.Children.Add(AvatarLabel(T.Suggestions, 12));
            foreach (int id in swaps)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(new StudioIcon { IconKey = "Avatar/" + id, Width = 28, Height = 28 });
                content.Children.Add(AvatarLabel(GameData.Avatars[id], 13));
                var suggestion = new Button { Content = content, Padding = new Thickness(5, 2, 3, 2), Margin = new Thickness(5, 2, 0, 2) };
                suggestion.SetResourceReference(BackgroundProperty, "Paper");
                AutomationProperties.SetName(suggestion, GameData.Avatars[id]);
                suggestion.Click += (_, _) => Edit(draft.Set(Index, id));
                Suggestions.Children.Add(suggestion);
            }
        }

        private static TextBlock AvatarLabel(string text, double size) => new()
        {
            Text = text, FontSize = size, Margin = new Thickness(4, 3, 4, 3),
            VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        private Button Member(int index)
        {
            int id = draft.Members[index];
            var name = GameData.Avatars[id];
            var card = new Button { ToolTip = name, AllowDrop = true };
            card.SetResourceReference(StyleProperty, "TeamPortrait");
            AutomationProperties.SetName(card, (index == 0 ? T.First : (index + 1).ToString()) + " · " + name);
            if (index == Index)
            {
                card.SetResourceReference(BackgroundProperty, "Selection");
                card.SetResourceReference(BorderBrushProperty, "PortraitOutline");
            }
            var content = new DockPanel();
            var caption = AvatarLabel(name, 13);
            caption.FontWeight = FontWeights.SemiBold;
            var roles = AvatarTags.Roles(id);
            var labels = new[]
            {
                (AvatarRole.OnField, UiText.Catalog.RoleOnField), (AvatarRole.OffField, UiText.Catalog.RoleOffField),
                (AvatarRole.Support, UiText.Catalog.RoleSupport), (AvatarRole.Heal, UiText.Catalog.RoleHeal),
                (AvatarRole.Shield, UiText.Catalog.RoleShield)
            };
            var role = AvatarLabel(string.Join(" · ", labels.Where(r => (roles & r.Item1) != 0).Select(r => r.Item2)), 11);
            role.Margin = new Thickness(2, 0, 2, 4);
            role.ToolTip = role.Text;
            role.SetResourceReference(ForegroundProperty, "Subtle");
            DockPanel.SetDock(role, Dock.Bottom);
            content.Children.Add(role);
            DockPanel.SetDock(caption, Dock.Bottom);
            content.Children.Add(caption);
            var art = new Grid();
            bool five = GameData.AvatarColors[id] == "5";
            art.Children.Add(new Border
            {
                Background = new LinearGradientBrush(five ? Color.FromRgb(162, 105, 66) : Color.FromRgb(107, 89, 158),
                    five ? Color.FromRgb(248, 218, 160) : Color.FromRgb(221, 191, 244), 48),
                CornerRadius = new CornerRadius(7, 7, 0, 0)
            });
            art.Children.Add(new StudioIcon { IconKey = "Avatar/" + id, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Bottom });
            art.Children.Add(new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(5), Margin = new Thickness(4),
                Background = new SolidColorBrush(Color.FromArgb(209, 28, 44, 65)),
                Child = new TextBlock { Text = index == 0 ? T.First : (index + 1).ToString(),
                    Foreground = Brushes.White, FontSize = 11, Margin = new Thickness(5, 1, 5, 2) }
            });
            var element = BuiltInImages.ElementForAvatar(id);
            if (element != null) art.Children.Add(new Image
            {
                Source = element, Width = 23, Height = 23, HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(3)
            });
            if (index == Index) art.Children.Add(new SelectionMark { Margin = new Thickness(4) });
            content.Children.Add(art);
            card.Content = content;
            card.Click += (_, _) => { if (draft.Select(index)) Render(); FocusCard(index); };
            card.PreviewKeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Alt || e.Key is not (Key.Left or Key.Right or Key.System)) return;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key is not (Key.Left or Key.Right)) return;
                e.Handled = true;
                Edit(draft.Move(index, index + (key == Key.Left ? -1 : 1)));
                FocusCard(Index);
            };
            Point start = default;
            card.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(Cards);
            card.PreviewMouseMove += (_, e) =>
            {
                if (!card.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var delta = e.GetPosition(Cards) - start;
                if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                card.ReleaseMouseCapture();
                DragDrop.DoDragDrop(card, new DataObject(typeof(Button), card), DragDropEffects.Move);
            };
            card.Drop += (_, e) =>
            {
                if (e.Data.GetData(typeof(Button)) is not Button source || !Cards.Children.Contains(source)) return;
                Edit(draft.Move(Cards.Children.IndexOf(source), index));
                e.Handled = true;
            };
            return card;
        }

        private void FocusCard(int index)
        {
            if (index >= 0 && index < Cards.Children.Count) Cards.Children[index].Focus();
        }
    }
}
