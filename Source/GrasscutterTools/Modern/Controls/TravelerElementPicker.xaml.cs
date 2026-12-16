// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal sealed partial class TravelerElementPicker : UserControl
    {
        internal AvatarElement? Selected { get; private set; }
        internal event Action<AvatarElement> Changed;

        internal TravelerElementPicker()
        {
            InitializeComponent();
            foreach (var element in AvatarFilters.ElementOrder) Add(element);
            Add(AvatarElement.Unknown);
        }

        private void Add(AvatarElement element)
        {
            var option = new RadioButton { Tag = element };
            AutomationProperties.SetName(option, CommandLabels.ElementName(element));
            if (element == AvatarElement.Unknown)
            {
                var symbol = new Path
                {
                    Data = Geometry.Parse("M23,13 A10,10 0 1 1 3,13 A10,10 0 1 1 23,13 M6,20 L20,6"),
                    StrokeThickness = 2, Width = 26, Height = 26
                };
                symbol.SetResourceReference(Shape.StrokeProperty, "Subtle");
                option.Content = symbol;
            }
            else
            {
                var image = new Image { Source = BuiltInImages.Element(element) };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                option.Content = image;
            }
            option.Checked += (_, _) =>
            {
                Selected = element;
                Changed?.Invoke(element);
            };
            Choices.Children.Add(option);
        }
    }
}
