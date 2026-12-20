// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;


namespace GrasscutterTools.Modern
{
    internal partial class ShenStudio : UserControl, IDisposable
    {
        private enum Operation { Servers, Status, Give, Heal, Teleport, Native }
        private readonly ShenClient client;
        private CancellationTokenSource pending;
        private Operation selected;
        private bool disposed;

        internal ShenStudio(ShenClient client, uint uid)
        {
            this.client = client;
            InitializeComponent();
            Region.Text = string.IsNullOrEmpty(client.Region) ? client.Endpoint.Authority : client.Region;
            Region.ToolTip = client.Endpoint.GetLeftPart(UriPartial.Authority);
            Player.Text = uid == 0 ? "" : uid.ToString(CultureInfo.InvariantCulture);
            ItemTitle.Text = UiText.Shen.ItemID;
            CountTitle.Text = UiText.Common.Quantity;
            ResultTitle.Text = UiText.Shen.ServerResponse;
            Output.Text = UiText.Shen.ChooseAnActionAndReviewTheParameters;
            Cancel.Content = UiText.Common.Cancel;
            Cancel.Click += (_, _) => pending?.Cancel();
            Submit.Click += SubmitClick;
            AutomationProperties.SetName(Item, ItemTitle.Text);
            AutomationProperties.SetName(Count, CountTitle.Text);
            AutomationProperties.SetName(Output, ResultTitle.Text);
            AutomationProperties.SetName(Native, UiText.Shen.NativeCommand);

            Choice(Operation.Servers, "\uE968", UiText.Shen.Servers);
            Choice(Operation.Status, "\uE77B", UiText.Shen.PlayerStatus);
            Choice(Operation.Give, "\uE719", UiText.Common.GiveItem);
            Choice(Operation.Heal, "\uE734", UiText.Shen.Heal);
            Choice(Operation.Teleport, "\uE707", UiText.Shen.Teleport);
            Choice(Operation.Native, "\uE756", UiText.Shen.NativeCommandLabel);

            foreach (var field in new[] { Player, Item, Count, X, Y, Z, Native })
                field.TextChanged += (_, _) => RefreshPreview();
            Select(uid == 0 ? Operation.Servers : Operation.Status);
        }

        private void Choice(Operation operation, string glyph, string title)
        {
            var row = new DockPanel();
            row.Children.Add(new TextBlock
            {
                Text = glyph, FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                Margin = new Thickness(0,0,9,0), VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap });
            var button = new Button
            {
                Tag = operation, Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(9,9,8,9), Margin = new Thickness(0,1,0,1)
            };
            AutomationProperties.SetName(button, title);
            button.Click += (_, _) => Select(operation);
            Choices.Children.Add(button);
        }

        private void Select(Operation operation)
        {
            selected = operation;
            foreach (Button button in Choices.Children)
            {
                if ((Operation)button.Tag == operation)
                {
                    button.SetResourceReference(BackgroundProperty, "Selection");
                    Heading.Text = AutomationProperties.GetName(button);
                }
                else button.ClearValue(BackgroundProperty);
            }
            Hint.Text = operation switch
            {
                Operation.Servers => UiText.Shen.ListThisRegionSNodesLoadAnd,
                Operation.Status => UiText.Shen.CheckPlayerAvailabilityAndGameNode,
                Operation.Give => UiText.Shen.UseAnItemIDFromTheOpen,
                Operation.Heal => UiText.Shen.HealTheSpecifiedPlayer,
                Operation.Teleport => UiText.Shen.EnterAbsoluteCoordinatesWithADecimalPoint,
                _ => UiText.Shen.OneOpenShenCommandAnExplicitTarget
            };
            PlayerRow.Visibility = Show(operation != Operation.Servers);
            GiveRow.Visibility = Show(operation == Operation.Give);
            PositionRow.Visibility = Show(operation == Operation.Teleport);
            Native.Visibility = Show(operation == Operation.Native);
            Submit.Content = IsQuery ? UiText.Shen.Query
                : UiText.Shen.Review;
            FormScroll.ScrollToTop();
            RefreshPreview();
        }

        private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
        private bool IsQuery => selected is Operation.Status or Operation.Servers;
        private static bool Positive(string text, out uint value) =>
            uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
        // Open-Shen resolves ~ from a player caller, never from the target UID.
        internal static bool IsAbsoluteCoordinate(string text) => ShenActions.IsAbsoluteCoordinate(text);

        private bool ReadInput(out uint uid, out string command)
        {
            uid = 0;
            command = null;
            if (selected == Operation.Servers) return true;
            if ((selected != Operation.Native || Player.Text.Length != 0) && !Positive(Player.Text, out uid)) return false;
            switch (selected)
            {
                case Operation.Status: return true;
                case Operation.Give:
                    if (!Positive(Item.Text, out var item) || !Positive(Count.Text, out var count)) return false;
                    command = $"give @{uid} {item} {count}";
                    break;
                case Operation.Heal: command = $"heal @{uid}"; break;
                case Operation.Teleport:
                    if (!IsAbsoluteCoordinate(X.Text) || !IsAbsoluteCoordinate(Y.Text) || !IsAbsoluteCoordinate(Z.Text)) return false;
                    command = $"tp @{uid} {X.Text} {Y.Text} {Z.Text}";
                    break;
                case Operation.Native:
                    command = Native.Text;
                    if (string.IsNullOrWhiteSpace(command) || command.Any(char.IsControl)) return false;
                    break;
            }
            return true;
        }

        private void RefreshPreview()
        {
            bool valid = ReadInput(out uint uid, out var line);
            Submit.IsEnabled = valid && pending == null;
            Stage.Text = !valid ? UiText.Shen.CheckInput
                : uid > 0 ? (selected == Operation.Native ? UiText.Shen.Default : "") + $"UID {uid}"
                : selected == Operation.Native ? UiText.Shen.NoDefaultUID : Region.Text;
            Preview.Text = valid ? line ?? (selected == Operation.Servers ? "ListServers" : $"GetPlayerStatus  ·  {uid}") : "—";
        }

        private async void SubmitClick(object sender, RoutedEventArgs e)
        {
            if (disposed || pending != null || !ReadInput(out uint uid, out var line)) return;
            if (!IsQuery)
            {
                string question = UiText.Shen.SendThisCommand;
                string message = $"{question}\n{Region.Text}   ·   {Stage.Text}\n\n{line}";
                if (selected == Operation.Native) message += "\n\n" + Hint.Text;
                if (WorkbenchDialog.Ask(message, "Open-Shen", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                    != MessageBoxResult.Yes) return;
            }

            using var operation = new CancellationTokenSource();
            pending = operation;
            Submit.IsEnabled = Inputs.IsEnabled = Choices.IsEnabled = false;
            Cancel.Visibility = Visibility.Visible;
            Stamp.Text = $"{DateTime.Now:T}  ·  {Heading.Text}  ·  {Stage.Text}";
            Output.Text = UiText.Shen.WaitingForReply;
            try
            {
                string result = selected switch
                {
                    Operation.Servers => await client.ProbeAsync(operation.Token),
                    Operation.Status => await client.PlayerStatusAsync(uid, operation.Token),
                    _ => await client.ExecuteAsync(line, uid, operation.Token)
                };
                if (!disposed) Output.Text = result;
            }
            catch (Exception ex)
            {
                if (disposed) return;
                string message = ex is OperationCanceledException ? UiText.Shen.StoppedWaiting : ex.Message;
                Output.Text = IsQuery ? message : message + "\n" +
                    UiText.Shen.VerifyTheResultBeforeRetrying;
            }
            finally
            {
                pending = null;
                if (!disposed)
                {
                    Inputs.IsEnabled = Choices.IsEnabled = true;
                    Cancel.Visibility = Visibility.Collapsed;
                    RefreshPreview();
                    Output.ScrollToHome();
                }
            }
        }

        public void Dispose()
        {
            disposed = true;
            pending?.Cancel();
        }
    }
}
