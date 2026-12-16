// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Modern
{
    internal partial class LoadoutStudio
    {
        internal static async Task CheckReview()
        {
            static void Check(bool value, string failure)
            {
                if (!value) throw new InvalidOperationException("Loadout: " + failure);
            }
            using var editor = new LoadoutStudio(new Loadout { AvatarId = 1002, IncludeAvatar = false });
            for (int i = 0; i < 240 && !editor.ready; ++i) await Task.Delay(25);
            Check(editor.ready && editor.preview.Length == 6, "default gear");
            editor.SwitchView(false, true);
            void Toggle(int slot)
            {
                var box = editor.reviewChecks[slot];
                box.IsChecked = box.IsChecked != true;
                box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            var before = editor.preview;
            editor.GivePieces.IsChecked = false;
            editor.GivePieces.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Toggle(4);
            editor.SwitchView(true);
            editor.SwitchView(false, true);
            Check(editor.reviewChecks.Count == 7, "bulk removal then restore just one piece");
            foreach (int slot in SlotOrder.Skip(1)) Toggle(slot);
            Check(editor.preview.SequenceEqual(before), "bulk restoration");
            Toggle(4);
            Toggle(0);
            Check(editor.preview.Length == 4 && !editor.preview.Contains(before[1]) &&
                !editor.preview.Contains(before[0]), "exclude weapon and flower");
            editor.SwitchCharacter(1003);
            Check(editor.CharacterId == 1003 && editor.omitted.Count == 0, "draft separation");
            editor.SwitchCharacter(1002);
            Check(editor.reviewChecks[4].IsChecked == false && editor.reviewChecks[0].IsChecked == false,
                "excluded items available after switching");
            Toggle(4);
            Toggle(0);
            Check(editor.preview.SequenceEqual(before), "restored items");
            foreach (var key in SlotOrder) Toggle(key);
            Toggle(0);
            Check(!editor.Generate.IsEnabled && !editor.Queue.IsEnabled, "empty checklist");
            Toggle(5);
            Check(editor.preview.Length == 1 && editor.preview[0] == before[3], "single item only");
            int commits = 0;
            editor.Prepared += (commands, fill) =>
            {
                Check(commands.SequenceEqual(editor.preview), "stale commands");
                commits++;
            };
            bool uid = Settings.Default.IsIncludeUID;
            try
            {
                Settings.Default.IsIncludeUID = !uid;
                editor.Accept(true);
                Check(commits == 0, "target changed");
                editor.Accept(false);
                Check(commits == 1, "enqueue after review");
            }
            finally { Settings.Default.IsIncludeUID = uid; }
        }
    }
}
