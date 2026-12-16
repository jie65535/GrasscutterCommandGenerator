// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using GrasscutterTools.Game;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class GachaStudio
    {
        private static readonly string[] WeightKeys = { "weights5", "weights4", "poolBalanceWeights5", "poolBalanceWeights4" };
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss";

        private static void Row(Panel host, params FrameworkElement[] controls)
        {
            var grid = new UniformGrid { Rows = 1 };
            foreach (var control in controls)
            {
                control.Margin = new Thickness(5, 0, 5, 8);
                grid.Children.Add(control);
            }
            host.Children.Add(grid);
        }

        private static StackPanel Field(string label, Control control)
        {
            var cell = new StackPanel();
            var text = new TextBlock { Text = label, ToolTip = label, FontSize = 13, Margin = new Thickness(2, 0, 0, 3),
                TextTrimming = TextTrimming.CharacterEllipsis };
            text.SetResourceReference(ForegroundProperty, "Subtle");
            cell.Children.Add(text);
            control.Height = 33;
            control.FontSize = 14;
            cell.Children.Add(control);
            return cell;
        }

        private FrameworkElement Input(string key, string label, string value, Func<string, JToken> parse, string hint, bool timestamp = false)
        {
            var input = new TextBox { Text = value, ToolTip = hint, Tag = key };
            input.TextChanged += (_, _) =>
            {
                JToken result = null;
                try { result = parse(input.Text); }
                catch (JsonException) { }
                catch (OverflowException) { }
                if (result == null)
                {
                    errors[input] = label + "  ·  " + hint;
                    input.BorderBrush = Brushes.IndianRed;
                    Mark();
                    return;
                }
                input.ClearValue(BorderBrushProperty);
                errors.Remove(input);
                Set(key, result);
                if (tab == 3) DrawChart();
            };
            var field = Field(label, input);
            if (!timestamp) return field;
            var choose = DateControls.ForTimestamp(input, DateFormat, utc: true);
            DockPanel.SetDock(choose, Dock.Right);
            field.Children.Remove(input);
            field.Children.Add(new DockPanel { Children = { choose, input } });
            return field;
        }

        private FrameworkElement Number(string key, string label, int max = int.MaxValue)
        {
            var hint = key == "scheduleId" ? Label("LblScheduleIdTip") : "0 – " + max;
            return Input(key, label, current[key].ToString(), text =>
            {
                if (!int.TryParse(text, out int n) || n < 0 || n > max) return null;
                if (key == "scheduleId" && banners.Any(b => b != current && b.Schedule == n)) return null;
                return new JValue(n);
            }, hint);
        }

        private FrameworkElement TimeField(string key, string label)
        {
            string value = DateTimeOffset.FromUnixTimeSeconds((int)current[key]).UtcDateTime.ToString(DateFormat, CultureInfo.InvariantCulture);
            return Input(key, label + " · UTC", value, text =>
            {
                if (!DateTimeOffset.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var date)) return null;
                return new JValue(checked((int)date.ToUnixTimeSeconds()));
            }, DateFormat + " · UTC", timestamp: true);
        }

        private FrameworkElement Choice(string key, string label, IEnumerable<(string id, string name)> options, bool number = false)
        {
            var list = options.ToList();
            var value = current[key].ToString();
            int selected = list.FindIndex(item => item.id == value);
            if (selected < 0)
            {
                selected = list.Count;
                list.Add((value, value));
            }
            var combo = new ComboBox { ToolTip = value, MaxDropDownHeight = 360 };
            if (key == "costItemId")
            {
                combo.ItemTemplate = (DataTemplate)Resources["WishCost"];
                combo.ItemsSource = list.Select(item => new { Name = item.name, IconKey = "Item/" + item.id }).ToList();
            }
            else combo.ItemsSource = list.Select(item => item.name).ToList();
            combo.SelectedIndex = selected;
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedIndex < 0) return;
                var id = list[combo.SelectedIndex].id;
                combo.ToolTip = id;
                Set(key, number ? new JValue(int.Parse(id)) : new JValue(id));
                if (key == "costItemId") Set("costItemId10", int.Parse(id));
            };
            return Field(label, combo);
        }

        private CheckBox Option(string key, string label)
        {
            var check = new CheckBox { IsChecked = (bool)current[key], Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
                VerticalContentAlignment = VerticalAlignment.Center, FontSize = 13 };
            check.SetResourceReference(ForegroundProperty, "Ink");
            check.Click += (_, _) => Set(key, check.IsChecked == true);
            return check;
        }

        private void BuildFields()
        {
            Fields.Children.Clear();
            Weights.Children.Clear();
            string note = UiText.Wishes.Comment;
            Row(Fields, Input("comment", note, (string)current["comment"], s => new JValue(s), note),
                Choice("bannerType", Label("LblBannerType"), new[]
                {
                    ("STANDARD", labels.GetString("CmbBannerType.Items")),
                    ("EVENT", labels.GetString("CmbBannerType.Items1")),
                    ("WEAPON", labels.GetString("CmbBannerType.Items2"))
                }));
            Row(Fields, Number("gachaType", Label("LblGachaType")), Number("scheduleId", Label("LblScheduleId")),
                Number("sortId", Label("LblSortId")), Number("gachaTimesLimit", UiText.Wishes.WishLimit));
            Row(Fields, Choice("prefabPath", Label("LblPrefabPath"), GameData.GachaBannerPrefabs.Select(it =>
                    ("GachaShowPanel_" + it.Key, it.Value + " · " + it.Key))),
                Choice("titlePath", Label("LblTitlePath"), GameData.GachaBannerTitles.Select(it =>
                    ("UI_GACHA_SHOW_PANEL_" + it.Key + "_TITLE", it.Value + " · " + it.Key))));
            Row(Fields, TimeField("beginTime", Label("LblBeginTime")), TimeField("endTime", Label("LblEndTime")));
            Row(Fields, Choice("costItemId", Label("LblCostItem"), new[] { ("224", Label("RbCostItem224")), ("223", Label("RbCostItem223")) }, true),
                Number("costItemAmount", Label("LblCostItemAmount1")), Number("costItemAmount10", Label("LblCostItemAmount10")));
            string FeaturedChance(int rank) => UiText.Wishes.FeaturedChanceOnAPull(rank);
            Row(Fields, Number("eventChance5", FeaturedChance(5), 100), Number("eventChance4", FeaturedChance(4), 100));
            Row(Fields, Option("removeC6FromPool", Label("ChkRemoveC6FormPool")),
                Option("autoStripRateUpFromFallback", Label("ChkAutoStripRateUpFromFallback")));

            FrameworkElement Weight(int index, string label)
            {
                var key = WeightKeys[index];
                return Input(key, Label(label), current[key].ToString(Formatting.None), text =>
                {
                    var pairs = JArray.Parse(text);
                    return ValidWeights(pairs) ? pairs : null;
                }, "[[1,75],[73,150],[90,10000]]");
            }
            Row(Weights, Weight(0, "LblWeight5"), Weight(1, "LblWeight4"));
            Weights.Children.Add(new TextBlock { Text = Label("GrpBalance"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(5, 8, 0, 10) });
            Row(Weights, Weight(2, "LblPoolWeight5"), Weight(3, "LblPoolWeight4"));
        }

        private static bool ValidWeights(JArray pairs) => pairs != null &&
            pairs.All(row => row is JArray { Count: 2 } pair &&
                pair.All(v => v.Type == JTokenType.Integer && int.TryParse(v.ToString(), out var n) && n >= 0));

        private void DrawChart()
        {
            if (tab != 3 || current == null || Plot.ActualWidth < 100) return;
            Plot.Children.Clear();
            WeightTitle.Text = UiText.Wishes.RarityWeights10000Units;
            if (current.Json["weights5"] == null || current.Json["weights4"] == null)
                WeightTitle.Text += "  ·  " + UiText.Wishes.IncludesLocalDefaults;
            double width = Plot.ActualWidth - 52;
            var sets = new[] { (JArray)current["weights5"], (JArray)current["weights4"] };
            var steps = sets.SelectMany(a => a).Select(p => (int)p[0]).ToList();
            double minX = steps.Contains(0) ? 0 : 1;
            double maxX = Math.Max(minX + 1, steps.DefaultIfEmpty().Max());
            double maxY = Math.Max(10000, sets.SelectMany(a => a).Select(p => (int)p[1]).DefaultIfEmpty().Max());
            double Left(double step) => 46 + width * (step - minX) / (maxX - minX);
            void Place(UIElement ui, double x, double y)
            {
                Canvas.SetLeft(ui, x);
                Canvas.SetTop(ui, y);
                Plot.Children.Add(ui);
            }
            for (int i = 0; i <= 4; i++)
            {
                var line = new Line { X2 = width };
                line.SetResourceReference(Shape.StrokeProperty, "Line");
                Place(line, 46, 11 + i * 28);
                Place(new TextBlock { Text = (maxY * (4 - i) / 4).ToString("0"), FontSize = 11 }, 2, 3 + i * 28);
            }
            foreach (var step in Enumerable.Range(0, 5).Select(i => Math.Round(minX + (maxX - minX) * i / 4)).Distinct())
                Place(new TextBlock { Text = step.ToString("0"), FontSize = 11, Width = 40, TextAlignment = TextAlignment.Center },
                    Left(step) - 20, 131);
            for (int s = 0; s < 2; s++)
            {
                var brush = s == 0 ? Brushes.DarkGoldenrod : Brushes.MediumPurple;
                var line = new Polyline { Stroke = brush, StrokeThickness = 2.5 };
                Place(line, 0, 0);
                Place(new TextBlock { Text = (5 - s) + "★", FontWeight = FontWeights.Bold, Foreground = brush }, 46 + width * .45 + 40 * s, 18);
                foreach (var pair in sets[s])
                {
                    double x = Left((int)pair[0]);
                    double y = 123 - 112.0 * (int)pair[1] / maxY;
                    line.Points.Add(new Point(x, y));
                    var hint = (5 - s) + "★  ·  " + UiText.Wishes.PullWeight(pair[0], pair[1]);
                    Place(new Ellipse { Width = 10, Height = 10, Fill = brush, ToolTip = hint }, x - 5, y - 5);
                }
            }
        }
    }
}
