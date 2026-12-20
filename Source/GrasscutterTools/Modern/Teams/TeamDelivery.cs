// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GrasscutterTools.Core.Teams;
using GrasscutterTools.Game;
using T = GrasscutterTools.UiText.Teams;

namespace GrasscutterTools.Modern
{
    internal sealed partial class TeamStudio
    {
        private bool gamePrompt;
        private bool removing;
        private Button selectedSlot;
        private Action pending;

        private ContextMenu combatMenu;

        private void ShowCombat()
        {
            Combat.Children.Clear();
            Button Add(string text, Action run)
            {
                var button = new Button { Content = text, Padding = new Thickness(7, 4, 7, 4),
                    Margin = new Thickness(0, 5, 5, 0), FontSize = 13 };
                QuickInput.Bind(button, owner, run);
                Combat.Children.Add(button);
                return button;
            }
            void Run(OperationKind kind) => owner.QuickAction(() => owner.PrepareAction(new GameOperation { Kind = kind }));
            bool energy = owner.Capabilities.Supports(new GameOperation { Kind = OperationKind.Energy });
            var ready = Add(energy ? UiText.Play.Ready : UiText.Play.Heal, () => Run(OperationKind.Restore));
            ready.ToolTip = owner.RestoreHint;

            if (combatMenu != null) combatMenu.IsOpen = false;
            var menu = combatMenu = new ContextMenu();
            void Choice(string label, Action action)
            {
                var item = new MenuItem { Header = label };
                Action invoke = null;
                item.Click += (_, _) => invoke?.Invoke();
                menu.Opened += (_, _) => invoke = QuickInput.Capture(owner, action);
                menu.Items.Add(item);
            }
            if (energy)
            {
                Choice(UiText.Play.Heal, () => Run(OperationKind.Heal));
                Choice(owner.EnergyLabel, () => Run(OperationKind.Energy));
            }
            if (owner.Capabilities.UsesOpenCommand)
                Choice(UiText.Play.BindKey + " · " + UiText.Play.Ready, owner.BindRestore);
            if (owner.Family == ServerFamily.AstaPS)
            {
                Choice(UiText.Play.Test, AskDps);
                Choice(UiText.Play.Stop, () => Run(OperationKind.DpsStop));
            }
            if (owner.Capabilities.Supports(new GameOperation { Kind = OperationKind.ClearEnemies }))
                Choice(UiText.Play.Clear, () => Run(OperationKind.ClearEnemies));
            if (menu.Items.Count == 0) return;
            var more = Add(T.More + " ▾", () => menu.IsOpen = true);
            menu.PlacementTarget = more;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        }

        private string lastSeconds = "60", lastTargets = "1";

        private void AskDps()
        {
            TestFields.Children.Clear();
            TextBox Field(string label, string initial)
            {
                TestFields.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
                var input = new TextBox { Text = initial, Width = 60, MaxLength = 3, Margin = new Thickness(6, 3, 12, 3) };
                AutomationProperties.SetName(input, label);
                TestFields.Children.Add(input);
                return input;
            }
            var seconds = Field(UiText.Play.Seconds, lastSeconds);
            var count = Field(UiText.Play.Targets, lastTargets);
            if (lastSeconds != "60" || lastTargets != "1")
            {
                var reset = new Button { Content = UiText.Commands.RestoreDefaults };
                reset.Click += (_, _) => { seconds.Text = "60"; count.Text = "1"; };
                TestFields.Children.Add(reset);
            }
            gamePrompt = true;
            Ask(UiText.Play.Test, UiText.Play.DpsInfo, owner.AutoExecute ? UiText.Play.Start : T.Prepare,
                QuickInput.Capture(owner, () =>
                {
                    if (!int.TryParse(seconds.Text, out int duration) || duration is < 1 or > 120 ||
                        !int.TryParse(count.Text, out int targets) || targets is < 1 or > 10)
                    {
                        Problem.Text = UiText.Play.Range;
                        return;
                    }
                    lastSeconds = duration.ToString();
                    lastTargets = targets.ToString();
                    CloseOverlay();
                    owner.QuickAction(() => owner.PrepareAction(new GameOperation
                        { Kind = OperationKind.DpsStart, Level = duration, Count = targets }));
                }));
            TestFields.Visibility = Visibility.Visible;
        }

        private void InitializeDelivery()
        {
            Combat.Unloaded += (_, _) => { if (combatMenu != null) combatMenu.IsOpen = false; };
            AutomationProperties.SetName(OtherSlot, T.More);
            OtherSlot.TextChanged += (_, _) =>
            {
                if (OtherSlot.Visibility == Visibility.Visible)
                    SelectPosition(int.TryParse(OtherSlot.Text, out var position) && position > 0 ? position : null);
            };
            Leave.Click += (_, _) => ShowPositions(!removing);
            QuickInput.Bind(Deploy, owner, () =>
            {
                if (owner.Capabilities.TeamSet) AskReplaceAll();
                else pending?.Invoke();
            });
        }

        internal void RefreshServer()
        {
            if (gamePrompt) CloseOverlay();
            ShowPositions(false);
        }

        // Keep the game position independent of the selected card in the local roster.
        // Removing a live slot must work even with an empty draft.
        private void ShowPositions(bool remove)
        {
            var server = owner.Capabilities;
            ShowCombat();
            removing = remove && server.UsesOpenCommand;
            pending = null;
            selectedSlot = null;
            OtherSlot.Visibility = Visibility.Collapsed;
            OtherSlot.Clear();
            Positions.Children.Clear();
            bool single = server.UsesOpenCommand && (Index >= 0 || removing);
            bool entire = server.TeamSet && Index >= 0;
            Plan.Visibility = Show(!removing);
            Grid.SetRow(GameBox, removing ? 0 : 1);
            Grid.SetRowSpan(GameBox, removing ? 2 : 1);
            GameBox.VerticalAlignment = removing ? VerticalAlignment.Center : VerticalAlignment.Stretch;
            GameBox.BorderThickness = removing ? new Thickness(1) : new Thickness(0, 1, 0, 0);
            GameBox.CornerRadius = new CornerRadius(removing ? 12 : 0);
            GameBox.Padding = removing ? new Thickness(12, 10, 12, 15) : new Thickness(0);
            GameBox.SetResourceReference(Border.BackgroundProperty, removing ? "Paper" : "Card");
            GameTitle.FontSize = removing ? 17 : 14;
            Positions.Margin = removing ? new Thickness(-2, 14, -2, 14) : new Thickness(-2, 6, -2, 6);
            GameHeader.Visibility = Show(server.UsesOpenCommand);
            GameTitle.Text = removing ? T.LeaveTitle : Index < 0 ? T.Game : T.Play(GameData.Avatars[Current]);
            Leave.Content = removing ? "‹  " + T.Back : T.Leave + "  ›";
            Joining.Visibility = Show(single && !removing);
            Joining.IconKey = single && !removing ? "Avatar/" + Current : null;
            Outcome.Visibility = Show(single || entire);
            Positions.Visibility = Show(single);
            Status.Text = store.Status != TeamResult.Success ? Error(store.Status) :
                store.HiddenCount > 0 ? T.Hidden : !server.UsesOpenCommand && !server.TeamSet ? T.Unsupported : "";
            if (entire)
            {
                Deploy.IsEnabled = true;
                Deploy.Content = T.SetParty(draft.Members.Count);
                OutcomeHint.Text = T.TeamLead(GameData.Avatars[draft.Members[0]]) + " · " + T.Count(draft.Members.Count);
                return;
            }
            if (!single) return;
            for (int i = 1; i <= 4; i++) AddPosition(T.Slot(i), i);
            AddPosition(removing ? T.Last : "+ " + T.Next, 0);
            AddPosition(T.More, null);
            SelectPosition(null);
        }

        private void AddPosition(string label, int? number)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                FontSize = 13, Margin = new Thickness(2), Padding = new Thickness(1, 6, 1, 6)
            };
            AutomationProperties.SetName(button, label);
            string background = removing ? "Card" : "Paper";
            button.SetResourceReference(BackgroundProperty, background);
            button.SetResourceReference(BorderBrushProperty, background);
            button.Click += (_, _) =>
            {
                if (selectedSlot != null)
                {
                    selectedSlot.SetResourceReference(BackgroundProperty, background);
                    selectedSlot.SetResourceReference(BorderBrushProperty, background);
                    selectedSlot.FontWeight = FontWeights.Normal;
                }
                bool deselect = selectedSlot == button;
                selectedSlot = deselect ? null : button;
                OtherSlot.Visibility = Visibility.Collapsed;
                OtherSlot.Clear();
                if (!deselect)
                {
                    button.SetResourceReference(BackgroundProperty, "Selection");
                    button.SetResourceReference(BorderBrushProperty, "Accent");
                    button.FontWeight = FontWeights.SemiBold;
                    if (!number.HasValue)
                    {
                        OtherSlot.Visibility = Visibility.Visible;
                        OtherSlot.Focus();
                    }
                }
                SelectPosition(deselect ? null : number);
            };
            Positions.Children.Add(button);
        }

        // Zero denotes the server's tail, never a player ID or a numeric slot.
        private void SelectPosition(int? position)
        {
            Deploy.IsEnabled = position.HasValue;
            if (position is not int slot)
            {
                Deploy.Content = T.ChooseSlot;
                OutcomeHint.Text = removing ? T.LeaveHint : T.SlotHint;
                pending = null;
                return;
            }

            GameOperation operation;
            if (removing)
            {
                operation = slot == 0 ? TeamActions.RemoveLast() : TeamActions.Remove(slot);
                Deploy.Content = slot == 0 ? T.RemoveLast : T.RemoveSlot(slot);
                OutcomeHint.Text = T.Keep;
            }
            else
            {
                string name = GameData.Avatars[Current];
                operation = slot == 0 ? TeamActions.Add(Current) : TeamActions.Replace(slot, Current);
                Deploy.Content = slot == 0 ? T.JoinEnd(name) : T.ReplaceSlot(name, slot);
                OutcomeHint.Text = slot == 0 ? T.AppendHint : T.ReplaceHint;
            }
            pending = BindOperation(operation);
        }

        private void AskReplaceAll()
        {
            if (Index < 0 || !IsVisible) return;
            var members = draft.Members.ToArray();
            Ask(T.ReplaceAll(members.Length),
                string.Join(" → ", members.Select(i => GameData.Avatars[i])) + "\n" + T.Replaced,
                owner.AutoExecute ? T.Confirm : T.Prepare, BindOperation(TeamActions.Set(members)));
            gamePrompt = true;
        }

        private Action BindOperation(GameOperation operation)
        {
            bool entire = owner.Capabilities.TeamSet;
            bool dispatched = false;
            var apply = QuickInput.Capture(owner, () =>
            {
                if (!IsVisible || entire != owner.Capabilities.TeamSet || (entire && !gamePrompt)) return;
                dispatched = true;
                if (gamePrompt) CloseOverlay();
                ShowPositions(false);
                owner.QuickAction(() => owner.PrepareAction(operation));
            });
            return () =>
            {
                apply();
                if (dispatched) return;
                RefreshServer();
                Status.Text = T.Changed;
            };
        }
    }
}
