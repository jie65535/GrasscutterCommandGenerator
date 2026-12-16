// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Core.Teams;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task CheckTeamStudio()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Team editor · " + name);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            var original = teamStudio;
            var command = form.CommandText;
            var count = form.CommandQueue.Count;
            try
            {
                form.SelectPage(form.Home);
                var page = form.Pages[nameof(PageTeams)];
                var ui = teamStudio = new TeamStudio(this, new TeamStore(path));
                form.SelectPage(page);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(ui.IsVisible && ui.Library.Items.Count == TeamStore.Recommended.Count &&
                    ui.Draft.Members.SequenceEqual(TeamStore.Recommended[0]) && !ui.Draft.CanUndo, "start on a recommendation");
                Check(ui.Recommended.TranslatePoint(new Point(), ui).X < ui.Mine.TranslatePoint(new Point(), ui).X,
                    "recommendations on the left");
                var selected = (Button)ui.Cards.Children[0];
                var frame = (Border)selected.Template.FindName("Frame", selected);
                Check(frame.BorderThickness == new Thickness(2) && frame.ActualHeight == selected.ActualHeight,
                    "one outline encloses both portrait and caption");
                try
                {
                    ApplyPalette(false);
                    selected.Focus();
                    var light = ((SolidColorBrush)frame.BorderBrush).Color;
                    Check(frame.BorderBrush == Resources["PortraitOutline"] && light.B > light.R,
                        "focus retains the blue selection outline");
                    ui.Recommended.Focus();
                    Check(frame.BorderBrush == Resources["PortraitOutline"], "focus leaving the card preserves selection");
                    ApplyPalette(true);
                    var dark = ((SolidColorBrush)frame.BorderBrush).Color;
                    Check(frame.BorderBrush == Resources["PortraitOutline"] && dark.B > dark.R && dark.G > light.G,
                        "the selected card switches to a lighter blue in dark mode");
                }
                finally { ApplyPalette(night); }
                Click(ui.NewTeam);
                var picker = (TeamPicker)ui.PickHost.Content;
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                void EnterQuery(string value)
                {
                    picker.Query.Text = value;
                    picker.Query.Focus();
                    picker.UpdateLayout();
                    picker.Query.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(picker.Query),
                        Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                }
                EnterQuery("100");
                Check(picker.CandidateIds.Length > 1 && picker.Characters.IsKeyboardFocusWithin && ui.PickHost.Content == picker &&
                    ui.Draft.Members.SequenceEqual(TeamStore.Recommended[0]), "ambiguous Enter focuses the first candidate without editing");
                EnterQuery("10000002");
                Check(ui.PickHost.Content == null && ui.Draft.Members.Single() == 1002, "full ID Enter selects a unique candidate");
                Click((Button)ui.Cards.Children[1]);
                picker = (TeamPicker)ui.PickHost.Content;
                RadioButton Slot(int index) => (RadioButton)picker.Roster.Children[index];
                Check(!picker.Choose(1002) && Slot(1).IsChecked == true, "no duplicate avatars");
                picker.Query.Text = "1003";
                picker.AvatarFacetBar.Elements.Children.OfType<ToggleButton>()
                    .Single(button => Equals(button.Tag, AvatarElement.Anemo)).IsChecked = true;
                var candidates = picker.CandidateIds;
                Slot(0).IsChecked = true;
                Check(Slot(1).IsChecked == false && picker.Heading.Text == UiText.Teams.ReplaceMember(GameData.Avatars[1002])
                    && ui.Draft.Members.Single() == 1002, "change the target without editing the roster");
                Slot(1).IsChecked = true;
                Check(picker.Heading.Text == UiText.Teams.PickMember && picker.Query.Text == "1003"
                    && picker.AvatarFacetBar.Active && picker.CandidateIds == candidates && picker.Choose(1003),
                    "return to the add slot without losing filters");
                Click(ui.First);
                Check(ui.Draft.Members.SequenceEqual(new[] { 1003, 1002 }), "make first");
                Click(ui.Swap);
                picker = (TeamPicker)ui.PickHost.Content;
                Check(Slot(0).IsChecked == true, "replace the selected member by default");
                Slot(1).IsChecked = true;
                Check(picker.Choose(1006) && ui.Draft.Members.SequenceEqual(new[] { 1003, 1006 })
                    && ui.Draft.SelectedIndex == 1, "replace the newly selected member");
                Click(ui.Undo);
                Check(ui.Draft.Members.SequenceEqual(new[] { 1003, 1002 }) && ui.Draft.SelectedIndex == 0,
                    "one undo restores both the roster and the original selection");
                Click(ui.Save);
                ui.TeamName.Text = "A";
                Click(ui.Confirm);
                Check(new TeamStore(path).Saved.Single().Members[0] == 1003, "saved order");
                Click(ui.NewTeam);
                Check(ui.CloseOverlay() && ui.Draft.OriginalName == "A" && ui.Draft.Members.Count == 2, "cancel new team");
                Click(ui.Recommended);
                Check(ui.Library.Items.Count == TeamStore.Recommended.Count, "switch back to recommendations");
                ui.Library.SelectedIndex = 0;
                Check(ui.Draft.Members.SequenceEqual(TeamStore.Recommended[0]) && ui.Draft.OriginalName == null, "copy to draft");
                Click(ui.Undo);
                Check(ui.Draft.OriginalName == "A", "undo recommendation");
                Click((Button)ui.Cards.Children[1]);
                Click(ui.Remove);
                var unfinished = ui.Draft;
                Click(ui.Recommended);
                ui.Library.SelectedIndex = 0;
                ui.Library.SelectedIndex = 1;
                Click(ui.Mine);
                Check(ui.Draft == unfinished && ui.Draft.Members.Single() == 1003, "return to unsaved team after browsing");
                Click(ui.Undo);
                Check(ui.Draft.SelectedIndex == 1 && ui.Draft.Members.SequenceEqual(new[] { 1003, 1002 }),
                    "undo still targets the last edit, not the last preview");
                Click((Button)ui.Cards.Children[0]);
                Click(ui.Remove);
                form.SelectPage(form.Pages[nameof(PageAvatar)]);
                form.SelectPage(page);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(ui.Draft.Members.SequenceEqual(new[] { 1002 }), "preserve unsaved edits");
                Click(ui.Swap);
                Check(((TeamPicker)ui.PickHost.Content).Choose(1006), "replace");
                Check(form.CommandText == command && form.CommandQueue.Count == count, "editing is local");

                void Choose(int index) => Click((Button)ui.Positions.Children[index]);
                Check(!ui.Deploy.IsEnabled && ui.Positions.IsVisible, "live position must be explicit");
                Choose(1);
                Check(ui.Deploy.IsEnabled && form.CommandText == command && form.CommandQueue.Count == count, "position is a preview");
                Choose(1);
                Check(!ui.Deploy.IsEnabled, "click again to clear position");
                Choose(0);
                var lines = form.CollectGenerated(() => Click(ui.Deploy));
                Check(lines.Length == 1 && lines[0].Contains("team set 1 10000006"), "replace first live slot");
                Check(!ui.Deploy.IsEnabled, "clear after operation");
                Choose(4);
                Check(form.CollectGenerated(() => Click(ui.Deploy)).Single().Contains("team add 10000006"), "join at end");
                Choose(5);
                ui.OtherSlot.Text = "0";
                Check(!ui.Deploy.IsEnabled, "invalid custom slot");
                ui.OtherSlot.Text = "6";
                Check(form.CollectGenerated(() => Click(ui.Deploy)).Single().Contains("team set 6 10000006"), "custom slot");
                Click(ui.Leave);
                Check(!ui.Plan.IsVisible && !ui.Deploy.IsEnabled, "separate removal from roster editing");
                Choose(0);
                Check(ui.CloseOverlay() && ui.Plan.IsVisible && !ui.Deploy.IsEnabled, "cancel removal clears the live selection");
                Click(ui.Leave);
                Choose(1);
                Check(form.CollectGenerated(() => Click(ui.Deploy)).Single().Contains("team remove 2"), "remove second live slot");
                Click(ui.Leave);
                Choose(4);
                Check(form.CollectGenerated(() => Click(ui.Deploy)).Single().Contains("team remove last"), "remove last live slot");
                Check(ui.Plan.IsVisible && ui.Draft.Members.Single() == 1006, "live actions preserve local draft");
                Click(ui.Save);
                Click(ui.Delete);
                Click(ui.Confirm);
                Check(!new TeamStore(path).Saved.Any(), "delete saved team");

                Click(ui.Recommended);
                ui.Library.SelectedIndex = 0;
                Click(ui.Remove);
                var customized = ui.Draft;
                ui.Library.SelectedIndex = 1;
                Click(ui.Save);
                ui.TeamName.Text = "B";
                Click(ui.Confirm);
                Check(ui.Draft.OriginalName == "B" && ui.Library.Items.Count == 2 && new TeamStore(path).Saved.Single().Name == "B",
                    "saving another team leaves the customized recommendation local and resumable");
                ui.Library.SelectedIndex = 0;
                Check(ui.Draft == customized && ui.Draft.CanUndo && ui.Draft.Members.Count == 3, "resume customized recommendation");
                Click(ui.NewTeam);
                Check(((TeamPicker)ui.PickHost.Content).Choose(1002) && ui.Draft.Members.Single() == 1002,
                    "new team starts independently");
                Click(ui.Remove);
                Click(ui.Recommended);
                ui.Library.SelectedIndex = 0;
                Click(ui.Mine);
                Check(ui.Draft.Members.Count == 0 && !ui.Save.IsEnabled, "return to an empty lineup safely");
                Click(ui.Undo);
                Check(ui.Draft.Members.Single() == 1002, "empty lineup keeps its undo history");
            }
            finally
            {
                form.SelectPage(form.Home);
                teamStudio = original;
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
