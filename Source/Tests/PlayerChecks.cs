// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GrasscutterTools.Core.Player;
using GrasscutterTools.Game.Props;
using GrasscutterTools.Pages;
using GrasscutterTools.Presentation.Features.Player;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void RunPlayerChecks()
        {
            static void Check(bool condition, string detail)
            {
                if (!condition) throw new InvalidOperationException("Player editor " + detail);
            }
            var lines = new List<string>();
            var batches = new List<string[]>();
            void Record(string verb, string args) => lines.Add((verb + " " + args).Trim());
            var player = new PlayerState(Record, batches.Add);
            using (var model = new PlayerViewModel(player, PlayerActions.States()))
            {
                model.Edit(player.World, "9");
                player.Step(player.World, 1);
                Check(lines.Count == 0 && player.World.Value == 8, "maximum");
                player.Step(player.World, -1);
                model.Edit(player.World, "7");
                Check(lines.SequenceEqual(new[] { "/prop worldlevel 7" }), "one step, unchanged binding");
                model.Edit(player.World, "7", true);
                Check(lines.Count == 2 && lines[0] == lines[1], "intentional reuse");

                model.Select(PlayerProperty.Values.Single(item => item.Id == "PLAYER_HCOIN"));
                model.Edit(player.Attribute, "-2147483648");
                player.Step(player.Attribute, -1);
                model.Edit(player.Attribute, "2147483647");
                player.Step(player.Attribute, 1);
                Check(lines.Count == 4 && lines[2] == "/prop player_hcoin -2147483648" &&
                    lines[3] == "/prop player_hcoin 2147483647", "signed limits");
                model.Select(PlayerProperty.Values.Single(item => item.Id == "IS_GAME_TIME_LOCKED"));
                Check(model.Binary && player.Attribute.Value == 1 && lines.Count == 4, "silent range clamp");
                model.SetBinary(false);
                Check(lines.Last() == "/prop is_game_time_locked off", "binary off");
                model.ChooseState(PlayerViewModel.Custom);
                model.EditCustom("2147483648");
                player.SetOpenState(true);
                Check(!model.CanApplyState && lines.Count == 5, "invalid open state");
                model.EditCustom("0");
                model.StepCustom(-1);
                player.SetOpenState(false);
                Check(lines.Count == 6 && lines.Last() == "/prop UnsetOpenState 0", "explicit zero");
                player.UnlockBoundaries();
                Check(batches.Count == 1 && batches[0].SequenceEqual(new[] { "/prop SetOpenState 47", "/prop SetOpenState 48" }),
                    "one boundary batch");
            }

            lines.Clear();
            using var page = new PageSetProp
            {
                SetCommand = Record,
                SetCommandBatch = batches.Add,
                RunCommands = _ => throw new InvalidOperationException("Player checks cannot dispatch")
            };
            page.CreateControl();
            page.OnLoad();
            using var editor = new PageEditor(page);
            static IEnumerable<FrameworkElement> Fields(FrameworkElement root)
            {
                yield return root;
                if (root is ItemsControl) yield break;
                foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<FrameworkElement>())
                    foreach (var field in Fields(child)) yield return field;
            }
            var world = Fields(editor.View).OfType<StackPanel>().Single(field =>
                AutomationProperties.GetAutomationId(field) == "NUDWorldLevel");
            var controls = world.Children.OfType<DockPanel>().Single().Children;
            var minus = controls.OfType<Button>().First();
            var plus = controls.OfType<Button>().Last();
            var input = controls.OfType<TextBox>().Single();
            var classic = (F.NumericUpDown)page.Controls.Find("NUDWorldLevel", true).Single();
            Check(lines.Count == 0 && !plus.IsEnabled, "silent initial render");
            minus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            plus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(lines.SequenceEqual(new[] { "/prop worldlevel 7", "/prop worldlevel 8" }) && classic.Value == 8,
                "one preparation per step");
            bool textEdit = false;
            classic.ValueChanged += (_, _) => textEdit = editor.EditingText;
            input.Text = "4";
            Check(textEdit && !editor.EditingText && classic.Value == 4 && lines.Count == 3,
                "typing suppresses modifier actions");
            classic.Value = 5;
            Check(input.Text == "5" && lines.Count == 4 && lines.Last() == "/prop worldlevel 5",
                "classic changes refresh WPF without a second preparation");
            Console.WriteLine("Player state and editor checks passed");
        }
    }
}
