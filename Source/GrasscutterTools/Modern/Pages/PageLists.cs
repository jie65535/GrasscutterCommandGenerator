// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        private static ListBox NewList(double height)
        {
            var list = new ListBox { Height = height, BorderThickness = new Thickness(0), Padding = new Thickness(2) };
            list.SetResourceReference(Control.BackgroundProperty, "Card");
            list.SetResourceReference(Control.ForegroundProperty, "Ink");
            ScrollViewer.SetCanContentScroll(list, true);
            VirtualizingPanel.SetIsVirtualizing(list, true);
            VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            return list;
        }

        // Keep a finite viewport for virtualization. Measure the actual card chrome, including
        // wrapped labels and the current tab's actions, instead of reserving a fixed offset.
        private void FillList(FrameworkElement list, int column)
        {
            const double minimum = 80;
            list.Height = minimum;
            var stack = columns[column];
            void Fit()
            {
                if (disposed || !list.IsVisible || list.ActualHeight <= 0 || View.ActualHeight <= 0) return;
                double other = stack.DesiredSize.Height - list.ActualHeight;
                double height = Math.Max(minimum, Math.Floor(View.ActualHeight - other));
                if (Math.Abs(list.Height - height) >= 1) list.Height = height;
            }
            View.SizeChanged += (_, _) => Fit();
            list.SizeChanged += (_, _) => Fit();
            list.IsVisibleChanged += (_, _) => Fit();
            // A tab's filters and actions may change height without resizing the window.
            foreach (FrameworkElement card in stack.Children)
                card.SizeChanged += (_, _) => Fit();
        }

        private FrameworkElement List(F.ListBox source)
        {
            var list = NewList(source.Name switch
            {
                "ListGiveItemLogs" or "ListMailItems" or "ListSubAttributionChecked" => 140,
                "ListFilteredWeathers" => 240,
                _ => 350
            });
            if (source.Name is "ListMailSelectableItems" or "ListMailList") FillList(list, 1);
            if (source.Name == "ListMailItems")
                View.SizeChanged += (_, e) => list.Height = Math.Max(96, Math.Floor(e.NewSize.Height * .25));
            if (source.Name == "ListSpawnLogs") FillList(list, 0);
            if (icons.TryGetValue(source, out var resolve)) list.ItemTemplate = IconRow(resolve, false);
            else list.SetResourceReference(ItemsControl.ItemTemplateProperty, "EditorItem");
            bool multiple = source.SelectionMode == F.SelectionMode.MultiExtended || source.SelectionMode == F.SelectionMode.MultiSimple;
            if (multiple) list.SelectionMode = source.SelectionMode == F.SelectionMode.MultiSimple ? SelectionMode.Multiple : SelectionMode.Extended;
            object[] snapshot = Array.Empty<object>();
            bindings.Add(() =>
            {
                if (source != resourceList && !source.Visible) return;
                if (snapshot.Length != source.Items.Count || !snapshot.SequenceEqual(source.Items.Cast<object>()))
                {
                    snapshot = source.Items.Cast<object>().ToArray();
                    // Resource rows already are the localized ID/name strings.
                    list.ItemsSource = source == resourceList ? snapshot : snapshot.Select(source.GetItemText).ToArray();
                }
                if (!multiple) list.SelectedIndex = source.SelectedIndex;
                else
                {
                    list.SelectedItems.Clear();
                    foreach (int i in source.SelectedIndices) list.SelectedItems.Add(list.Items[i]);
                }
            });
            list.SelectionChanged += (_, _) => Change(() =>
            {
                if (!multiple) source.SelectedIndex = list.SelectedIndex;
                else
                {
                    var selected = list.SelectedItems.Cast<object>().Select(list.Items.IndexOf).ToArray();
                    source.ClearSelected();
                    foreach (int i in selected) source.SetSelected(i, true);
                }
            });
            if (source == resourceList)
                for (var owner = source.Parent; owner != null; owner = owner.Parent)
                    if (owner is Pages.PageSpawn spawn) return SpawnResults(list, spawn);
            return list;
        }

        private FrameworkElement Shortcuts(F.FlowLayoutPanel source)
        {
            var panel = new WrapPanel();
            F.LinkLabel[] snapshot = Array.Empty<F.LinkLabel>();
            bindings.Add(() =>
            {
                var links = source.Controls.OfType<F.LinkLabel>().ToArray();
                if (!snapshot.SequenceEqual(links))
                {
                    panel.Children.Clear();
                    foreach (var link in links)
                    {
                        var action = ActionButton(link.Text, () => ((F.IButtonControl)link).PerformClick());
                        action.Margin = new Thickness(3);
                        panel.Children.Add(action);
                    }
                    snapshot = links;
                }
                for (var i = 0; i < links.Length; i++)
                {
                    var button = (Button)panel.Children[i];
                    button.ToolTip = links[i].Tag;
                    ((TextBlock)button.Content).Text = links[i].Text;
                }
            });
            return panel;
        }

        private FrameworkElement Checks(F.CheckedListBox source)
        {
            var list = NewList(200);
            // The page-order checklist shares the scrolling settings column with other cards.
            View.SizeChanged += (_, e) => list.Height = Math.Max(160, Math.Floor(e.NewSize.Height * .5));
            string[] snapshot = Array.Empty<string>();
            bindings.Add(() =>
            {
                var values = source.Items.Cast<object>().Select(source.GetItemText).ToArray();
                if (!snapshot.SequenceEqual(values))
                {
                    snapshot = values;
                    list.Items.Clear();
                    for (int i = 0; i < values.Length; i++)
                    {
                        int index = i;
                        var box = new CheckBox { Content = values[i], VerticalContentAlignment = VerticalAlignment.Center };
                        box.SetResourceReference(Control.ForegroundProperty, "Ink");
                        box.Click += (_, _) => Change(() =>
                        {
                            source.SelectedIndex = index;
                            source.SetItemChecked(index, box.IsChecked == true);
                        });
                        list.Items.Add(box);
                    }
                }
                for (int i = 0; i < values.Length; i++)
                    ((CheckBox)list.Items[i]).IsChecked = source.GetItemChecked(i);
                list.SelectedIndex = source.SelectedIndex;
                if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            });
            list.SelectionChanged += (_, _) => Change(() => source.SelectedIndex = list.SelectedIndex);
            return list;
        }

        private FrameworkElement Tasks(F.ListView source)
        {
            var list = NewList(336);
            bindings.Add(() =>
            {
                while (list.Items.Count > source.Items.Count) list.Items.RemoveAt(list.Items.Count - 1);
                for (int i = 0; i < source.Items.Count; i++)
                {
                    if (i == list.Items.Count)
                    {
                        int index = i;
                        var check = new CheckBox { VerticalContentAlignment = VerticalAlignment.Center };
                        check.SetResourceReference(Control.ForegroundProperty, "Ink");
                        check.Click += (_, _) => Change(() => source.Items[index].Checked = check.IsChecked == true);
                        list.Items.Add(check);
                    }
                    var item = source.Items[i];
                    var box = (CheckBox)list.Items[i];
                    box.Content = string.Join("   ·   ", item.SubItems.Cast<F.ListViewItem.ListViewSubItem>().Select(s => s.Text));
                    box.ToolTip = box.Content;
                    box.IsChecked = item.Checked;
                }
                list.SelectedIndex = source.SelectedIndices.Count == 0 ? -1 : source.SelectedIndices[0];
            });
            list.SelectionChanged += (_, _) => Change(() =>
            {
                source.SelectedIndices.Clear();
                if (list.SelectedIndex >= 0) source.Items[list.SelectedIndex].Selected = true;
            });
            source.ItemChecked += Schedule;
            detach.Add(() => source.ItemChecked -= Schedule);
            return list;
        }

        private FrameworkElement Tree(F.TreeView source)
        {
            var tree = new TreeView { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            FillList(tree, 0);
            tree.SetResourceReference(Control.ForegroundProperty, "Ink");
            VirtualizingPanel.SetIsVirtualizing(tree, true);
            VirtualizingPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling);
            TreeViewItem Create(F.TreeNode node)
            {
                var header = new TextBlock { Text = node.Text, Padding = new Thickness(6,5,6,5), Cursor = Cursors.Hand };
                var item = new TreeViewItem { Header = header };
                item.SetResourceReference(Control.ForegroundProperty, "Ink");
                if (node.Nodes.Count > 0)
                {
                    item.Items.Add("");
                    item.Expanded += (_, _) =>
                    {
                        if (!(item.Items[0] is string)) return;
                        item.Items.Clear();
                        foreach (F.TreeNode child in node.Nodes) item.Items.Add(Create(child));
                    };
                }
                RowActivation.BindHeader(header, pressed =>
                {
                    item.Focus();
                    item.IsSelected = true;
                    if (node.Nodes.Count > 0) item.IsExpanded = !item.IsExpanded;
                    var button = pressed == MouseButton.Right ? F.MouseButtons.Right : F.MouseButtons.Left;
                    Change(() => nodes[source](source, new F.TreeNodeMouseClickEventArgs(node, button, 1, 0, 0)));
                });
                return item;
            }
            foreach (F.TreeNode node in source.Nodes) tree.Items.Add(Create(node));
            return tree;
        }
    }
}
