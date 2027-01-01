// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Pages;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    // The existing page owns command generation, validation and saved state. Only WPF
    // elements enter the visual tree. Bindings live for one visit to the editor.
    internal sealed partial class PageEditor : IDisposable
    {
        internal TextBox SearchField { get; private set; }

        private readonly StackPanel[] columns = { new(), new() };
        private readonly Dictionary<F.Control, EventHandler> clicks = new();
        private readonly Dictionary<F.Control, Func<bool>> visibility = new();
        private readonly Dictionary<F.Control, F.KeyEventHandler> keys = new();
        private readonly Dictionary<F.TreeView, F.TreeNodeMouseClickEventHandler> nodes = new();
        private readonly Dictionary<F.TabPage, Action<StackPanel>> tabs = new();
        private readonly Dictionary<F.Control, (Func<string> Title, Func<bool> Ready)> actions = new();
        private readonly Dictionary<F.Control, string> radioGroups = new();
        private readonly List<Action> bindings = new();
        private readonly List<Action> detach = new();
        private readonly F.ListBox resourceList;
        private readonly Workbench workbench;
        private readonly BasePage localDraftPage;
        private readonly HashSet<F.Control> commandControls = new();
        private readonly Dictionary<F.Button, Action> localButtons = new();
        internal bool UsesOpenCommand => workbench?.Capabilities.UsesOpenCommand ?? true;
        internal bool IsShen => workbench?.IsShen == true;
        internal ShenCatalog Available => workbench?.ActiveShen?.Catalog ?? ShenCatalog.Empty;
        private bool updating, pending, disposed;
        internal F.TextBox Capture { get; set; }
        internal Grid View { get; } = new Grid();

        internal PageEditor(BasePage page, Workbench workbench = null)
        {
            this.workbench = workbench;
            if (page is PageSpawn or PageSetProp) localDraftPage = page;
            resourceList = page.ResourceList;
            page.BuildEditor(this);
            if (page is PageSpawn spawn && !Available.CanSpawn) workbench?.SpawnOptions(columns[1], this, spawn);
            int count = columns[1].Children.Count == 0 ? 1 : 2;
            for (int i = 0; i < count; i++)
            {
                View.ColumnDefinitions.Add(new ColumnDefinition());
                var scroll = new ScrollViewer
                {
                    Content = columns[i], HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Margin = count == 1 ? new Thickness(0) : i == 0 ? new Thickness(0,0,7,0) : new Thickness(7,0,0,0)
                };
                Grid.SetColumn(scroll, i);
                View.Children.Add(scroll);
            }
            Refresh();
        }

        internal void RefreshCapabilities() => Refresh();
        internal void OpenCommandOnly(params F.Control[] controls) => commandControls.UnionWith(controls);
        internal void LocalButton(F.Button button, Action save) => localButtons[button] = save;

        public void Dispose()
        {
            disposed = true;
            foreach (var cleanup in detach) cleanup();
            detach.Clear();
        }

        // Use the logical tree so controls inside a collapsed expander are discoverable
        // before WPF has created their visual children. Do not enumerate list contents.
        internal void Reveal(string id)
        {
            FrameworkElement Locate(FrameworkElement parent)
            {
                if (AutomationProperties.GetAutomationId(parent) == id) return parent;
                if (parent is ItemsControl or TextBlock) return null;
                foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<FrameworkElement>())
                    if (Locate(child) is { } found) return found;
                return null;
            }

            var field = Locate(View);
            if (field == null) return;
            Border card = null;
            for (var parent = field.Parent; parent != null; parent = LogicalTreeHelper.GetParent(parent))
            {
                if (parent is Expander expander) expander.IsExpanded = true;
                if (parent is Border section) card = section;
                if (parent == View) break;
            }
            card?.SetResourceReference(Border.BorderBrushProperty, "Accent");
            View.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (disposed || !field.IsVisible) return;
                // Scroll without focusing a potentially destructive action on Enter.
                (card ?? field).BringIntoView();
                field.BringIntoView();
            }));
        }

        private void Schedule(object sender, EventArgs args)
        {
            if (pending || disposed || updating) return;
            pending = true;
            View.Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(Refresh));
        }

        private void Refresh()
        {
            if (disposed || updating) return;
            pending = false;
            updating = true;
            try { foreach (var read in bindings) read(); }
            finally { updating = false; }
        }

        private void Change(Action write)
        {
            if (updating || disposed) return;
            if (localDraftPage != null && !UsesOpenCommand)
            {
                // These legacy controls publish on selection or text changes. Keep their
                // synchronous draft separate from the last command in the shared dock.
                var set = localDraftPage.SetCommand;
                var get = localDraftPage.GetCommand;
                string draft = null;
                localDraftPage.SetCommand = (verb, args) => draft = (verb + " " + args).Trim();
                localDraftPage.GetCommand = () => draft;
                try { write(); }
                finally
                {
                    localDraftPage.SetCommand = set;
                    localDraftPage.GetCommand = get;
                }
            }
            else write();
            Refresh();
        }

        // A paste/undo may raise ValueChanged synchronously while Ctrl is held.
        // Only explicit actions should use Ctrl, Alt or Shift as command modifiers.
        internal bool EditingText { get; private set; }
        private void ChangeText(Action write)
        {
            if (updating || disposed) return;
            var previous = EditingText;
            EditingText = true;
            try { Change(write); }
            finally { EditingText = previous; }
        }

        internal static F.Control[] Row(params F.Control[] fields) => fields;
        internal void ShowWhen(F.Control field, Func<bool> condition) => visibility[field] = condition;
        internal void Click(F.Control field, EventHandler handler) => clicks[field] = handler;
        internal void Scroll(F.TrackBar field, EventHandler handler) => clicks[field] = handler;
        internal void KeyDown(F.Control field, F.KeyEventHandler handler) => keys[field] = handler;
        internal void NodeMouseClick(F.TreeView tree, F.TreeNodeMouseClickEventHandler handler) => nodes[tree] = handler;
        internal void Tab(F.TabPage page, params F.Control[][] rows) => tabs[page] = panel => AddRows(panel, rows);
        internal void ButtonState(F.Button field, Func<string> title, Func<bool> ready) => actions[field] = (title, ready);

        internal void TabOptions(F.TabPage page, string id, string title, Func<string> summary, params F.Control[][] rows)
        {
            tabs[page] += panel =>
            {
                var body = new StackPanel();
                AddRows(body, rows);
                var heading = new TextBlock { TextWrapping = TextWrapping.Wrap };
                var expander = new Expander { Header = heading, Content = body, Margin = new Thickness(4,8,4,4) };
                AutomationProperties.SetAutomationId(expander, id);
                panel.Children.Add(expander);
                string last = null;
                bindings.Add(() =>
                {
                    string current = summary() ?? "";
                    if (last == current) return;
                    // A new visit must show any values that will still affect spawning.
                    // If closed manually, the live summary remains visible.
                    if (current.Length > 0 && string.IsNullOrEmpty(last)) expander.IsExpanded = true;
                    last = current;
                    heading.Text = current.Length == 0 ? title : title + "  ·  " + current;
                    heading.SetResourceReference(TextBlock.ForegroundProperty, current.Length == 0 ? "Ink" : "Accent");
                    AutomationProperties.SetName(expander, heading.Text);
                });
            };
        }

        internal void Section(int column, string title, params F.Control[][] rows) =>
            BuildSection(column, title, false, rows);

        internal void FoldedSection(int column, string title, params F.Control[][] rows) =>
            BuildSection(column, title, true, rows);

        private void BuildSection(int column, string title, bool folded, F.Control[][] rows)
        {
            var body = SectionCard(column, title, folded);
            AddRows(body, rows);
        }

        private StackPanel SectionCard(int column, string title, bool folded = false) =>
            SectionCard(columns[column], title, folded);

        internal static StackPanel SectionCard(Panel parent, string title, bool folded = false)
        {
            var body = new StackPanel();
            var card = new Border
            {
                Child = body, CornerRadius = new CornerRadius(13), Padding = new Thickness(18,16,18,14),
                Margin = new Thickness(0,0,0,14), BorderThickness = new Thickness(1)
            };
            card.SetResourceReference(Border.BackgroundProperty, "Card");
            card.SetResourceReference(Border.BorderBrushProperty, "Line");
            parent.Children.Add(card);
            var heading = CardHeading(title);
            if (folded)
            {
                heading.Margin = new Thickness(0);
                heading.Children.RemoveAt(0);
                card.Child = null;
                card.Child = new Expander { Header = heading, Content = body };
                card.Padding = new Thickness(12,10,12,10);
            }
            else if (!string.IsNullOrWhiteSpace(title))
            {
                heading.Margin = new Thickness(2,0,0,10);
                body.Children.Add(heading);
            }
            return body;
        }

        internal static DockPanel CardHeading(string title)
        {
            var heading = new DockPanel();
            heading.Children.Add(new TextBlock
            {
                Text = "✦", Foreground = Brushes.DarkGoldenrod, FontSize = 17, Margin = new Thickness(0,0,9,0)
            });
            heading.Children.Add(new TextBlock
            {
                Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            return heading;
        }

        private void AddRows(StackPanel body, F.Control[][] rows, Action<F.Control, FrameworkElement> arrange = null)
        {
            foreach (var fields in rows)
            {
                var row = new Grid();
                bool axes = fields.Length == 3 && (fields[0].Name is "NUDEntityPosX" or "NUDAiwiRotateX") &&
                    fields.All(f => f is F.NumericUpDown);
                foreach (var field in fields)
                {
                    var element = axes ? Number((F.NumericUpDown)field, "XYZ"[row.Children.Count].ToString()) : Make(field);
                    bool compact = field.Name.StartsWith("LblClear") ||
                        field.Name is "LblMailRecipientLabel" or "LblMailTitleLabel" or "LblMailSenderLabel";
                    var width = compact ? GridLength.Auto : new GridLength(field is F.Label && fields.Length > 1 ? .78 : 1, GridUnitType.Star);
                    var col = new ColumnDefinition { Width = width };
                    if (field.Name is "LblMailTitleLabel" or "LblMailSenderLabel")
                    {
                        Grid.SetIsSharedSizeScope(body, true);
                        col.SharedSizeGroup = "MailLabel";
                    }
                    Grid.SetColumn(element, row.ColumnDefinitions.Count);
                    row.ColumnDefinitions.Add(col);
                    row.Children.Add(element);
                    element.Margin = new Thickness(4,5,4,5);
                    if (field is F.NumericUpDown &&
                        field.Name is "NUDPermUID" or "NUDAccountUid" or "NUDBanUID")
                    {
                        element.HorizontalAlignment = HorizontalAlignment.Right;
                        element.Width = 248;
                    }
                    element.Tag = field;
                    AutomationProperties.SetAutomationId(element, field.Name);
                    arrange?.Invoke(field, element);
                    actions.TryGetValue(field, out var state);
                    bindings.Add(() =>
                    {
                        bool visible = field == resourceList || field.Visible && (element is not TextBlock || !string.IsNullOrWhiteSpace(field.Text));
                        if (visible && visibility.TryGetValue(field, out var show)) visible = show();
                        element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                        col.Width = visible ? width : new GridLength(0);
                        element.IsEnabled = field.Enabled && (UsesOpenCommand || !commandControls.Contains(field)) &&
                            (state.Ready == null || state.Ready()) &&
                            (field != taskSave || taskIntervalValid);
                    });
                    field.EnabledChanged += Schedule;
                    field.TextChanged += Schedule;
                    field.VisibleChanged += Schedule;
                    detach.Add(() =>
                    {
                        field.EnabledChanged -= Schedule;
                        field.TextChanged -= Schedule;
                        field.VisibleChanged -= Schedule;
                    });
                }
                if (axes) ArrangeAxes(row);
                body.Children.Add(row);
            }
        }

        private static void ArrangeAxes(Grid row)
        {
            // Keep all three editors alive when resizing so the caret and unfinished values survive.
            foreach (var _ in row.Children) row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.SizeChanged += (_, e) =>
            {
                if (!e.WidthChanged) return;
                const int axisWidth = 8 + 20 + 2 * 29 + 100; // margins, axis, step buttons, input
                bool stack = e.NewSize.Width < 3 * axisWidth;
                for (int i = 0; i < row.Children.Count; i++)
                {
                    var element = row.Children[i];
                    Grid.SetColumn(element, stack ? 0 : i);
                    Grid.SetColumnSpan(element, stack ? 3 : 1);
                    Grid.SetRow(element, stack ? i : 0);
                }
            };
        }

        private FrameworkElement Make(F.Control field)
        {
            if (field == taskDelay) return TaskInterval(taskDelay);
            switch (field)
            {
                case F.TabControl tabsControl: return Pages(tabsControl);
                case F.FlowLayoutPanel flow: return Shortcuts(flow);
                case F.CheckedListBox checkList: return Checks(checkList);
                case F.ListView view: return Tasks(view);
                case F.TreeView tree: return Tree(tree);
                case F.ListBox list: return List(list);
                case F.ComboBox combo: return Choices(combo);
                case F.NumericUpDown number: return Number(number);
                case F.TextBox text: return Input(text);
                case F.DateTimePicker date: return Date(date);
                case F.RadioButton radio: return Switch(radio);
                case F.CheckBox check: return Switch(check);
                case F.TrackBar track:
                    var slider = new Slider { Minimum = track.Minimum, Maximum = track.Maximum, IsSnapToTickEnabled = true };
                    bindings.Add(() => slider.Value = track.Value);
                    slider.ValueChanged += (_, _) => Change(() =>
                    {
                        track.Value = (int)slider.Value;
                        clicks[track](track, EventArgs.Empty);
                    });
                    return slider;
                case F.PictureBox picture:
                    var image = new Image { MaxHeight = 395, Stretch = Stretch.Uniform };
                    if (picture.Name == "GrasscutterToolsSupport")
                    {
                        image.MaxWidth = image.MaxHeight = 180;
                        image.HorizontalAlignment = HorizontalAlignment.Center;
                        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                    }
                    if (picture.Image == null) return image;
                    using (var stream = new System.IO.MemoryStream())
                    {
                        picture.Image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                        stream.Position = 0;
                        image.Source = System.Windows.Media.Imaging.BitmapFrame.Create(stream,
                            System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    }
                    return image;
                case F.ProgressBar progress:
                    var bar = new ProgressBar { Height = 12, Minimum = progress.Minimum, Maximum = progress.Maximum };
                    bindings.Add(() => bar.Value = progress.Value);
                    return bar;
                case F.IButtonControl:
                case F.Label _ when clicks.ContainsKey(field):
                    var button = ActionButton(field.Text, () =>
                    {
                        if (!UsesOpenCommand && commandControls.Contains(field)) return;
                        if (actions.TryGetValue(field, out var state) && !state.Ready()) return;
                        if (!UsesOpenCommand && field is F.Button draft && localButtons.TryGetValue(draft, out var save)) save();
                        else if (field is F.IButtonControl action) action.PerformClick();
                        else clicks[field](field, EventArgs.Empty);
                    }, field is F.Button);
                    bindings.Add(() => ((TextBlock)button.Content).Text = actions.TryGetValue(field, out var state)
                        ? state.Title() : PlayerLabel(field));
                    return button;
                case F.Label _ when field.Name is "LblRightButtonClickTip" or "LblDefaultTagTip" or
                    "LblAMPluginIntroduction" or "LblInfiniteHpTip" or "LblIncludeUidTip":
                    return Explanation(field);
                default:
                    var label = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                    label.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                    bindings.Add(() => label.Text = PlayerLabel(field));
                    return label;
            }
        }

        private FrameworkElement Explanation(F.Control source)
        {
            var mark = new TextBlock
            {
                FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14,
                Text = source.Name == "LblRightButtonClickTip" ? "\uE962" : "\uE946", Margin = new Thickness(0,3,9,0)
            };
            mark.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            var note = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 20 };
            note.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            bindings.Add(() => note.Text = PlayerLabel(source));
            var strip = new Border
            {
                Background = Brushes.Transparent, Padding = new Thickness(11,8,11,8), CornerRadius = new CornerRadius(8),
                Child = new DockPanel { Children = { mark, note } }
            };
            strip.SetResourceReference(Border.BackgroundProperty, "Paper");
            return strip;
        }

        private Button ActionButton(string label, Action action, bool emphasis = false)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                MinHeight = 36, Padding = new Thickness(9,7,9,7)
            };
            button.SetResourceReference(Control.BackgroundProperty, emphasis ? "Selection" : "Paper");
            button.Click += (_, _) => Change(action);
            return button;
        }

        private static string PlayerLabel(F.Control field) => field.Name switch
        {
            "LblEntitySpawnPostion" => UiText.Player.Position,
            "LblAiwiRotate" => UiText.Player.Rotation,
            "LblRightButtonClickTip" => UiText.Player.LeftClickUsesYourChoiceAboveRight,
            "LblDefaultTagTip" => UiText.Player.TheseChoicesApplyToTagsMarkedDefault,
            "ChkAutoStart" => UiText.Player.StartTheProxyWhenTheToolOpens,
            "ChkIncludeUID" => UiText.Player.TargetPlayerUID,
            "LblIncludeUidTip" => UiText.Player.WithAGameCodeActionsDefaultTo,
            _ => field.Text
        };

        private FrameworkElement Switch(F.ButtonBase source)
        {
            System.Windows.Controls.Primitives.ToggleButton toggle;
            if (source is F.RadioButton radio)
            {
                // The WPF layout can split one WinForms group across several rows.
                var parent = radio.Parent ?? radio;
                if (!radioGroups.TryGetValue(parent, out var group))
                    radioGroups.Add(parent, group = Guid.NewGuid().ToString("N"));
                toggle = new RadioButton { GroupName = group };
                toggle.Checked += (_, _) => Change(() => radio.Checked = true);
                bindings.Add(() => toggle.IsChecked = radio.Checked);
                radio.CheckedChanged += Schedule;
                detach.Add(() => radio.CheckedChanged -= Schedule);
            }
            else
            {
                var check = (F.CheckBox)source;
                toggle = new CheckBox { IsThreeState = check.ThreeState };
                void Commit(object sender, RoutedEventArgs e) => Change(() => check.CheckState = toggle.IsChecked switch
                {
                    true => F.CheckState.Checked,
                    false => F.CheckState.Unchecked,
                    null => F.CheckState.Indeterminate
                });
                toggle.Checked += Commit;
                toggle.Unchecked += Commit;
                toggle.Indeterminate += Commit;
                bindings.Add(() => toggle.IsChecked = check.CheckState == F.CheckState.Indeterminate ? null : check.Checked);
                check.CheckStateChanged += Schedule;
                detach.Add(() => check.CheckStateChanged -= Schedule);
            }
            var label = new TextBlock { TextWrapping = TextWrapping.Wrap };
            toggle.Content = label;
            toggle.VerticalContentAlignment = VerticalAlignment.Center;
            toggle.MinHeight = 32;
            bindings.Add(() =>
            {
                label.Text = PlayerLabel(source);
                AutomationProperties.SetName(toggle, label.Text);
            });
            return toggle;
        }

        private FrameworkElement Pages(F.TabControl source)
        {
            var root = new StackPanel();
            var buttons = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0,0,0,9) };
            root.Children.Add(buttons);
            foreach (F.TabPage page in source.TabPages)
            {
                var button = ActionButton(page.Text, () => source.SelectedTab = page);
                if (source.Name == "TCSpawnSettings")
                {
                    button.Padding = new Thickness(3, 6, 3, 6);
                    ((TextBlock)button.Content).Text = page.Text.Replace("AttackModifier", "Attack Modifier")
                        .Replace("AttackInfused", "Attack Infused");
                }
                button.Margin = new Thickness(2);
                buttons.Children.Add(button);
                var container = new StackPanel();
                root.Children.Add(container);
                tabs[page](container);
                bindings.Add(() =>
                {
                    bool selected = page == source.SelectedTab;
                    container.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
                    button.SetResourceReference(Control.BackgroundProperty, selected ? "Selection" : "Paper");
                    if (selected) button.SetResourceReference(Control.BorderBrushProperty, "Accent");
                    else button.ClearValue(Control.BorderBrushProperty);
                });
            }
            source.SelectedIndexChanged += Schedule;
            detach.Add(() => source.SelectedIndexChanged -= Schedule);
            return root;
        }

        private TextBox Field(F.Control source)
        {
            var box = new TextBox { MinHeight = 36, Tag = source };
            box.SetResourceReference(Control.BackgroundProperty, "Paper");
            if (keys.TryGetValue(source, out var handler))
                box.PreviewKeyDown += (_, e) =>
                {
                    if (source != Capture && e.Key != Key.Enter) return;
                    var key = e.Key == Key.System ? e.SystemKey : e.Key;
                    var args = new F.KeyEventArgs((F.Keys)KeyInterop.VirtualKeyFromKey(key) | F.Control.ModifierKeys);
                    Change(() => handler(source, args));
                    e.Handled = true;
                };
            return box;
        }

        private FrameworkElement Input(F.TextBox field)
        {
            if (field.Name is "TxtToken" or "TxtRemoteToken")
            {
                var secret = new PasswordBox { MinHeight = 36, Padding = new Thickness(9,6,9,6), VerticalContentAlignment = VerticalAlignment.Center };
                secret.SetResourceReference(Control.BackgroundProperty, "Paper");
                secret.SetResourceReference(Control.ForegroundProperty, "Ink");
                secret.SetResourceReference(Control.BorderBrushProperty, "Line");
                bindings.Add(() => { if (secret.Password != field.Text) secret.Password = field.Text; });
                secret.PasswordChanged += (_, _) => Change(() => field.Text = secret.Password);
                secret.KeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter && keys.TryGetValue(field, out var enter))
                        Change(() => enter(field, new F.KeyEventArgs(F.Keys.Enter)));
                };
                return secret;
            }
            var box = Field(field);
            if (field.Name.EndsWith("Filter", StringComparison.Ordinal) || field.Name is "TxtCustomName" or "TxtTag")
            {
                var hint = field.Name switch
                {
                    "TxtTag" => UiText.Player.TaskNameEGDailySupplies,
                    "TxtCustomName" => UiText.Player.SearchOrEnterAName,
                    "TxtEntityFilter" => UiText.Player.FindEntitiesByNameOrID,
                    _ => Localization.LocalizationService.WorkbenchText("Filter")
                };
                if (field.Name.EndsWith("Filter", StringComparison.Ordinal)) SearchField = box;
                TextField.SetHint(box, hint);
                TextField.SetClearable(box, true);
                AutomationProperties.SetName(box, hint);
            }
            if (field.Name is "TxtMailContent" or "TxtMailTitle" or "TxtMailSender")
                TextField.SetClearable(box, true);
            if (field.Multiline)
            {
                box.Height = 90;
                box.AcceptsReturn = field.Name != "TxtMailContent" || !Available.Has(ShenUsage.Mail);
                box.TextWrapping = TextWrapping.Wrap;
                box.VerticalContentAlignment = VerticalAlignment.Top;
                box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            }
            box.MaxLength = field.MaxLength;
            box.IsReadOnly = field.ReadOnly;
            bindings.Add(() => { if (box.Text != field.Text) box.Text = field.Text; });
            box.TextChanged += (_, _) => ChangeText(() => field.Text = box.Text);
            return box;
        }

        private TextBox MailRecipient(F.NumericUpDown field)
        {
            var input = Field(field);
            string label = UiText.Player.RecipientUID;
            AutomationProperties.SetName(input, label);
            TextField.SetHint(input, label);
            TextField.SetClearable(input, true);
            decimal observed = -1;
            bindings.Add(() =>
            {
                if (observed == field.Value) return;
                observed = field.Value;
                input.Text = observed == 0 ? "" : observed.ToString(CultureInfo.InvariantCulture);
            });
            input.TextChanged += (_, _) => ChangeText(() =>
            {
                // Preserve invalid drafts, including after blur. Never fall back to the
                // previous player's UID or prepare a broadcast while "Player" is selected.
                bool valid = int.TryParse(input.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0;
                observed = field.Value = valid ? id : 0;
            });
            return input;
        }

        private FrameworkElement Number(F.NumericUpDown field, string axis = null)
        {
            if (field.Name == "NUDMailRecipient") return MailRecipient(field);
            var row = new DockPanel();
            var box = Field(field);
            if (axis != null)
            {
                var label = new TextBlock { Text = axis, Width = 20, VerticalAlignment = VerticalAlignment.Center };
                label.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                row.Children.Add(label);
                AutomationProperties.SetLabeledBy(box, label);
            }
            box.TextAlignment = TextAlignment.Center;
            bool spawnField = field.Name is ("NUDEntityAmout" or "NUDEntityLevel") && Available.CanSpawn;
            var maximum = spawnField && field.Name == "NUDEntityAmout" ? 50 : field.Maximum;
            var format = field.DecimalPlaces == 0 ? NumberStyles.Integer : NumberStyles.Number;
            bool Parse(out decimal value) => decimal.TryParse(box.Text, format, CultureInfo.CurrentCulture, out value)
                && value >= field.Minimum && value <= maximum;
            void Reset() => box.Text = field.Value.ToString("F" + field.DecimalPlaces);
            void Step(bool up)
            {
                if (spawnField) invalidSpawnFields.Remove(field);
                if (!up) field.DownButton();
                else if (field.Value < maximum) field.UpButton();
            }
            var minus = ActionButton("−", () => Step(false));
            var plus = ActionButton("+", () => Step(true));
            minus.Width = plus.Width = 29;
            DockPanel.SetDock(plus, Dock.Right);
            row.Children.Add(minus);
            row.Children.Add(plus);
            row.Children.Add(box);
            bindings.Add(() =>
            {
                if ((!spawnField || !invalidSpawnFields.Contains(field)) &&
                    (!box.IsKeyboardFocused || Parse(out var n) && n != field.Value)) Reset();
                box.ToolTip = $"{field.Minimum} – {maximum}";
                minus.IsEnabled = field.Value > field.Minimum;
                plus.IsEnabled = field.Value < maximum;
            });
            box.TextChanged += (_, _) =>
            {
                if (disposed) return;
                if (Parse(out var value))
                {
                    if (spawnField) invalidSpawnFields.Remove(field);
                    ChangeText(() => field.Value = value);
                }
                else if (spawnField)
                {
                    invalidSpawnFields.Add(field);
                    Refresh();
                }
            };
            box.LostKeyboardFocus += (_, _) => { if (!spawnField || !invalidSpawnFields.Contains(field)) Reset(); };
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Up) Change(() => Step(true));
                else if (e.Key == Key.Down) Change(() => Step(false));
                else return;
                e.Handled = true;
            };
            return row;
        }

        private FrameworkElement Date(F.DateTimePicker picker)
        {
            var panel = new StackPanel();
            if (picker.Name != "DTPDelay")
            {
                var calendar = new DatePicker { Margin = new Thickness(0,0,0,6) };
                DateControls.Configure(calendar);
                calendar.DisplayDateStart = picker.MinDate.Date;
                calendar.DisplayDateEnd = picker.MaxDate.Date;
                calendar.SelectedDateChanged += (_, _) => Change(() =>
                {
                    if (calendar.SelectedDate is not DateTime day) return;
                    var next = day + picker.Value.TimeOfDay;
                    picker.Value = next < picker.MinDate ? picker.MinDate : next > picker.MaxDate ? picker.MaxDate : next;
                });
                bindings.Add(() => calendar.SelectedDate = picker.Value.Date);
                panel.Children.Add(calendar);
            }
            var time = Field(picker);
            time.ToolTip = "HH:mm:ss";
            bindings.Add(() => { if (!time.IsKeyboardFocused) time.Text = picker.Value.ToString("HH:mm:ss"); });
            time.TextChanged += (_, _) =>
            {
                if (TimeSpan.TryParse(time.Text, out var delay) && delay >= TimeSpan.Zero && delay.TotalDays < 1)
                    Change(() => picker.Value = picker.Value.Date + delay);
            };
            time.LostKeyboardFocus += (_, _) => time.Text = picker.Value.ToString("HH:mm:ss");
            panel.Children.Add(time);
            return panel;
        }
    }
}
