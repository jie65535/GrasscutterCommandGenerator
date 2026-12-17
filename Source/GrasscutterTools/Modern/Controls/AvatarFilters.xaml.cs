// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal sealed partial class AvatarFilters : UserControl
    {
        internal enum Kind { Formal = 1, Unofficial = 2 }

        // Choices within a group are alternatives. Each additional group narrows the result.
        internal readonly struct State
        {
            private readonly int elements;
            private readonly AvatarRole roles;
            private readonly int weapons;
            // Zero keeps the default: formal selected, unofficial unselected.
            private readonly int kindChanges;

            private State(int elements, AvatarRole roles, int weapons, int kindChanges) =>
                (this.elements, this.roles, this.weapons, this.kindChanges) = (elements, roles, weapons, kindChanges);
            internal bool Active => elements != 0 || roles != AvatarRole.None || weapons != 0 || kindChanges != 0;
            private static int Bit(AvatarElement element) => 1 << (int)element;

            internal bool Matches(int id) =>
                ((kindChanges ^ (int)Kind.Formal) & (int)(CatalogTraits.Formal(id) ? Kind.Formal : Kind.Unofficial)) != 0 &&
                (elements == 0 || (elements & Bit(AvatarTags.Element(id))) != 0) &&
                (roles == AvatarRole.None || (roles & AvatarTags.Roles(id)) != 0) &&
                (weapons == 0 || (weapons & (1 << LoadoutWeapons.Type(id))) != 0);

            internal State Toggle(object tag) => tag switch
            {
                AvatarElement element => new State(elements ^ Bit(element), roles, weapons, kindChanges),
                AvatarRole role => new State(elements, roles ^ role, weapons, kindChanges),
                int type => new State(elements, roles, weapons ^ (1 << type), kindChanges),
                Kind kind => new State(elements, roles, weapons, kindChanges ^ (int)kind),
                _ => throw new ArgumentException(nameof(tag))
            };

            internal bool Includes(object tag) => tag switch
            {
                AvatarElement element => (elements & Bit(element)) != 0,
                AvatarRole role => (roles & role) != 0,
                int type => (weapons & (1 << type)) != 0,
                Kind kind => ((kindChanges ^ (int)Kind.Formal) & (int)kind) != 0,
                _ => false
            };
        }

        internal State Selection { get; private set; }
        internal bool Active => Selection.Active;
        internal bool Matches(int catalogId) => Selection.Matches(catalogId);
        internal event Action Changed;
        private double roleWidth;

        internal static readonly AvatarElement[] ElementOrder =
        {
            AvatarElement.Pyro, AvatarElement.Hydro, AvatarElement.Anemo, AvatarElement.Electro,
            AvatarElement.Dendro, AvatarElement.Cryo, AvatarElement.Geo
        };

        public AvatarFilters()
        {
            InitializeComponent();
            foreach (var element in ElementOrder) AddElement(element, CommandLabels.ElementName(element));

            AddWeapon(11401, UiText.Catalog.Sword);
            AddWeapon(12401, UiText.Catalog.Claymore);
            AddWeapon(13401, UiText.Catalog.Polearm);
            AddWeapon(14401, UiText.Catalog.Catalyst);
            AddWeapon(15401, UiText.Catalog.Bow);
            var crossbow = new Path
            {
                Width = 24, Height = 24, StrokeThickness = 1.6, Stretch = Stretch.Uniform,
                Data = Geometry.Parse("M2 4Q12 16 22 4 M2 4L22 4 M12 1V23 M9 20L12 23 15 20")
            };
            crossbow.SetResourceReference(Shape.StrokeProperty, "Ink");
            Add(Weapons, 16, UiText.Catalog.Crossbow, crossbow);

            Add(Kinds, Kind.Formal, UiText.Catalog.FormalAvatars, new TextBlock { Text = UiText.Catalog.FormalAvatars });
            Add(Kinds, Kind.Unofficial, UiText.Catalog.UnofficialAvatars, new TextBlock { Text = UiText.Catalog.UnofficialAvatars });

            AddRole(AvatarRole.OnField, UiText.Catalog.RoleOnField, "M8 1 L10 6 15 6 11 10 12 15 8 12 4 15 5 10 1 6 6 6Z");
            AddRole(AvatarRole.OffField, UiText.Catalog.RoleOffField, "M1 6L8 2 15 6 8 10Z M1 10L8 14 15 10");
            AddRole(AvatarRole.Support, UiText.Catalog.RoleSupport, "M2 8L8 2 14 8 M2 14L8 8 14 14");
            AddRole(AvatarRole.Heal, UiText.Catalog.RoleHeal, "M6 1H10V6H15V10H10V15H6V10H1V6H6Z");
            AddRole(AvatarRole.Shield, UiText.Catalog.RoleShield, "M8 1L14 3V7Q14 12 8 15Q2 12 2 7V3Z");

            AutomationProperties.SetName(Reset, UiText.Common.ClearFilters);
            Reset.ToolTip = UiText.Common.ClearFilters;
            Reset.Click += (_, _) => Clear();
            Reset.IsEnabled = false;
        }

        private void AddElement(AvatarElement element, string name)
        {
            var image = new Image { MaxWidth = 22, MaxHeight = 22, Source = BuiltInImages.Element(element) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Add(Elements, element, name, image);
        }

        private void AddWeapon(int iconId, string name) =>
            Add(Weapons, iconId / 1000, name, new StudioIcon { IconKey = "Weapon/" + iconId, MaxWidth = 26, MaxHeight = 26 });

        private void AddRole(AvatarRole role, string name, string shape)
        {
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = new Path
            {
                Width = 16, Height = 16, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round,
                Margin = new Thickness(0, 0, 4, 0), Data = Geometry.Parse(shape)
            };
            icon.SetResourceReference(Shape.StrokeProperty, "Ink");
            label.Children.Add(icon);
            var text = new TextBlock { Text = name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(text);
            Add(Roles, role, name, label);
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            roleWidth = Math.Max(roleWidth, text.DesiredSize.Width + 32);
        }

        private void Add(Panel panel, object tag, string name, UIElement content)
        {
            ToggleButton button = panel == Kinds ? new CheckBox { Margin = new Thickness(4, 5, 16, 4) } : new ToggleButton();
            button.Tag = tag;
            button.ToolTip = name;
            button.Content = content;
            button.IsChecked = Selection.Includes(tag);
            AutomationProperties.SetName(button, name);
            void Update(object sender, RoutedEventArgs args)
            {
                if (Selection.Includes(tag) == (button.IsChecked == true)) return;
                Selection = Selection.Toggle(tag);
                Reset.IsEnabled = Selection.Active;
                Changed?.Invoke();
            }
            button.Checked += Update;
            button.Unchecked += Update;
            panel.Children.Add(button);
        }

        internal void Clear()
        {
            if (!Active) return;
            Restore(default);
            Changed?.Invoke();
        }

        // A page visit restores the query and filters together before rebuilding the results.
        internal void Restore(State state)
        {
            Selection = state;
            Reset.IsEnabled = state.Active;
            foreach (ToggleButton button in Elements.Children) button.IsChecked = state.Includes(button.Tag);
            foreach (ToggleButton button in Weapons.Children) button.IsChecked = state.Includes(button.Tag);
            foreach (ToggleButton button in Roles.Children) button.IsChecked = state.Includes(button.Tag);
            foreach (ToggleButton button in Kinds.Children) button.IsChecked = state.Includes(button.Tag);
        }

        protected override Size MeasureOverride(Size constraint)
        {
            bool stackWeapons = constraint.Width < 420;
            if (Grid.GetRow(Weapons) != (stackWeapons ? 1 : 0))
            {
                Grid.SetRow(Weapons, stackWeapons ? 1 : 0);
                Grid.SetColumn(Weapons, stackWeapons ? 0 : 2);
                Grid.SetColumnSpan(Weapons, stackWeapons ? 3 : 1);
                Grid.SetColumnSpan(Elements, stackWeapons ? 3 : 1);
                WeaponDivider.Visibility = stackWeapons ? Visibility.Collapsed : Visibility.Visible;
            }
            double labelsWidth = Math.Max(335, roleWidth * Roles.Children.Count);
            bool compact = constraint.Width < 300 + labelsWidth;
            if (Grid.GetRow(Roles) != (compact ? 1 : 0))
            {
                Grid.SetRow(Roles, compact ? 1 : 0);
                Grid.SetColumn(Roles, compact ? 0 : 1);
                Grid.SetColumnSpan(Roles, compact ? 3 : 1);
                Roles.Margin = new Thickness(compact ? 0 : 8, 0, 0, 0);
                Roles.Width = compact ? double.NaN : labelsWidth;
            }
            foreach (ToggleButton button in Roles.Children)
            {
                var panel = (StackPanel)button.Content;
                panel.Children[0].Visibility = constraint.Width < roleWidth * Roles.Children.Count
                    ? Visibility.Collapsed : Visibility.Visible;
            }
            return base.MeasureOverride(constraint);
        }
    }
}
