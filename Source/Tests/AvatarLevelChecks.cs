// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Servers;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private async Task RunAvatarLevelChecks()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Avatar levels · " + detail);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var previousPage = current;
            var visits = catalogVisits.ToArray();
            var inputs = catalogInputs.ToArray();
            var draft = form.CommandText;
            var queue = form.CommandQueue.ToArray();
            try
            {
                form.SelectPage(form.Home);
                catalogVisits.Clear();
                catalogInputs.Clear();
                var page = form.Pages[nameof(PageAvatar)];
                form.SelectPage(page);
                Filter.Text = "1002";
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                var level = fields["Level"].Input;
                var row = (DockPanel)level.Parent;
                var plus = row.Children.OfType<Button>().Single(button => Equals(button.Content, "+"));
                var minus = row.Children.OfType<Button>().Single(button => Equals(button.Content, "−"));
                var presets = ((Panel)row.Parent).Children.OfType<UniformGrid>()
                    .Single(grid => grid.Children.OfType<Button>().Any(button => Equals(button.ToolTip, "95")));
                Check(fields["Level"].Min == 1 && fields["Level"].Max == 100 && level.Text == "90",
                    "expanded range keeps the default level");
                Check(presets.Children.OfType<Button>().Select(button => button.ToolTip?.ToString())
                    .SequenceEqual(new[] { "1", "70", "80", "90", "95", "100" }), "old presets plus 95 and 100");
                fields["Constellation"].Input.Text = "2";
                fields["Skill"].Input.Text = "7";
                foreach (int expected in new[] { 95, 100, 100 })
                {
                    Click(plus);
                    Check(level.Text == expected.ToString(), "90 → 95 → 100 and upper clamp");
                    Check(form.CollectGenerated(MakeCommand).SequenceEqual(new[] {
                        Forms.FormMain.WithTarget($"/give 1002 lv{expected} c2 sl7") }), "new levels reach the command preview");
                }
                foreach (var (start, expected) in new[] { (1, 2), (80, 81), (89, 90), (91, 92), (94, 95), (96, 97), (99, 100) })
                {
                    level.Text = start.ToString();
                    Check(AutomationProperties.GetName(plus).EndsWith("+ 1", StringComparison.Ordinal), "ordinary step accessibility");
                    Click(plus);
                    Check(level.Text == expected.ToString(), "other plus steps remain one level");
                }
                foreach (var (start, expected) in new[] { (1, 1), (90, 89), (95, 90), (100, 95) })
                {
                    level.Text = start.ToString();
                    Check(AutomationProperties.GetName(minus).EndsWith(start is 95 or 100 ? "− 5" : "− 1", StringComparison.Ordinal),
                        "minus step accessibility");
                    Click(minus);
                    Check(level.Text == expected.ToString(), "100 → 95 → 90 and lower clamp");
                }
                level.Text = "100";
                foreach (int expected in new[] { 95, 90, 89 })
                {
                    Click(minus);
                    Check(level.Text == expected.ToString(), "consecutive minus steps");
                }
                foreach (int target in new[] { 95, 100 })
                {
                    Click(presets.Children.OfType<Button>().Single(button => Equals(button.ToolTip, target.ToString())));
                    Check(level.Text == target.ToString(), "new preset changes the level");
                }
                for (int value = 1; value <= 100; value++)
                {
                    level.Text = value.ToString();
                    Check(form.CollectGenerated(MakeCommand).Single().Contains($"lv{value} "), "manual level " + value);
                }
                foreach (var invalid in new[] { "0", "101", "invalid" })
                {
                    level.Text = invalid;
                    Check(form.CollectGenerated(MakeCommand).Length == 0, "reject out-of-range or invalid input");
                }
                level.Text = "100";
                var inspector = Parameters.Children.OfType<AvatarInspector>().Single();
                Click((Button)((UniformGrid)inspector.Children[0]).Children[1]);
                Check(form.CollectGenerated(MakeCommand).SequenceEqual(new[] {
                    Forms.FormMain.WithTarget("/give avatars lv100 c2 sl7") }), "all-character grant supports 100");
                var classic = (F.NumericUpDown)page.Controls.Find("NUDAvatarLevel", true).Single();
                Check(classic.Minimum == 1 && classic.Maximum == 100 && classic.Value == 90,
                    "classic range expands without changing the default");

                Search();
                Filter.Text = "1002";
                Check(fields["Level"].Max == 100, "global character search uses the same range");
                form.SelectPage(form.Pages[nameof(PageGiveWeapon)]);
                Filter.Text = "11509";
                Check(fields["Level"].Max == 90, "weapon range stays unchanged");
                fields["Level"].Input.Text = "80";
                Click(((Panel)fields["Level"].Input.Parent).Children.OfType<Button>().Single(button => Equals(button.Content, "+")));
                Check(fields["Level"].Input.Text == "81", "other pages keep their original plus step");

                var labels = new CommandLabels();
                foreach (int value in new[] { 95, 100 })
                {
                    var action = new GameOperation { Kind = OperationKind.Avatar, Id = 1002, Level = value };
                    var native = ShenActions.Build(action, 12345);
                    Check(native.SequenceEqual(new[] { "avatar add @12345 10000002", $"avatar level @12345 10000002 {value}" }) &&
                        CommandPreview.FriendlyDetails(string.Join(" | ", native), labels, ServerFamily.OpenShen)?.Contains("Lv." + value) == true,
                        "native character grant and preview support " + value);
                }
                foreach (int invalid in new[] { 0, 101 })
                    Check(ShenActions.Build(new GameOperation { Kind = OperationKind.Avatar, Id = 1002, Level = invalid }, 12345).Length == 0,
                        "native character range boundary");
                Check(ShenActions.Build(new GameOperation { Kind = OperationKind.Weapon, Id = 11509, Level = 95 },
                    12345, ServerCapabilities.For(ServerFamily.OpenShen, ShenFeatures.Weapon)).Length == 0,
                    "native weapon cap stays unchanged");
                Check(form.CommandText == draft && form.CommandQueue.SequenceEqual(queue), "editing and previews leave drafts and queue unchanged");
            }
            finally
            {
                form.SelectPage(form.Home);
                catalogVisits.Clear();
                foreach (var visit in visits) catalogVisits.Add(visit.Key, visit.Value);
                catalogInputs.Clear();
                foreach (var input in inputs) catalogInputs.Add(input.Key, input.Value);
                form.SelectPage(previousPage ?? form.Home);
            }
        }
    }
}
