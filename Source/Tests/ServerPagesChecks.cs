// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private async Task WalkServerPages(ServerFamily expected)
        {
            var initial = current;
            var text = form.CommandText;
            var queue = form.CommandQueue.Count;
            var pages = form.Pages.Values.ToArray();
            var session = CurrentSession;
            if (session == null || Family != expected) throw new InvalidOperationException("Missing server fixture");
            bool shen = expected == ServerFamily.OpenShen;
            var tasks = pages.OfType<PageTasks>().Single();
            var shortcuts = pages.OfType<PageHotKey>().Single();
            var features = IndexFeatures(shen);
            bool propertyActions = !shen && visiblePages.Any(p => p is PageSetProp);
            foreach (var keyword in new[] { "godmode", "unlimited stamina", "无限能量", "unlock map", "openstate" })
                if (features.ContainsKey(keyword) != propertyActions)
                    throw new InvalidOperationException($"Unexpected search availability on {expected}: {keyword}");

            foreach (var page in pages)
            {
                form.SelectPage(page);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                UpdateLayout();
                // The same classic controls are reused after navigating away or switching layouts.
                if (tasks.LocalEditingOnly != (shen && page == tasks) ||
                    shortcuts.LocalEditingOnly != (shen && page == shortcuts))
                    throw new InvalidOperationException($"Incorrect local editing state on {expected} {page.Name}");
                if (page is PageCustomCommands)
                {
                    var library = (CommandLibrary)EditorSlot.Content;
                    library.Create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (library.Pull.Visibility != (shen ? Visibility.Collapsed : Visibility.Visible) ||
                        library.Draft.Text != (shen ? "" : text))
                        throw new InvalidOperationException($"Incorrect command library draft on {expected}");
                    library.Draft.Text = "local draft";
                    library.Pull.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (library.Draft.Text != (shen ? "local draft" : text))
                        throw new InvalidOperationException($"Incorrect command bar import on {expected}");
                    library.Cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                if (current != page || CurrentSession != session || form.CommandText != text || form.CommandQueue.Count != queue)
                    throw new InvalidOperationException($"Unexpected change opening {expected} {page.Name}");
                if (page is PageHome)
                {
                    var hint = expected == ServerFamily.OpenShen ? UiText.Help.LevelAndConstellations : UiText.Help.TalentsAndStats;
                    var avatar = Launchers.Children.OfType<Button>().FirstOrDefault(b => b.Tag is PageAvatar);
                    if (cardsForShen != (expected == ServerFamily.OpenShen) || avatar?.Content is DockPanel panel &&
                        !panel.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<TextBlock>()).Any(t => t.Text == hint))
                        throw new InvalidOperationException($"Incorrect home shortcuts on {expected}");
                }
                bool unavailable = page is PageMail or PageTasks or PageHotKey or PageSceneTag
                    or PageSetProp or PageSpawn or PageCustomCommands or PageTeams or PageWeather or PageManagement;
                if (ServerHint.IsVisible != (expected == ServerFamily.OpenShen && unavailable))
                    throw new InvalidOperationException($"Incorrect capability hint on {expected} {page.Name}");
                if (expected != ServerFamily.OpenShen) continue;
                if (page is PageSpawn or PageMail or PageSetProp && ServerHint.Text != UiText.Shen.BrowseOnly)
                    throw new InvalidOperationException("Missing command explanation for " + page.Name);
                if (page is PageTasks or PageHotKey or PageCustomCommands && ServerHint.Text != UiText.Catalog.LocalEditingOnly)
                    throw new InvalidOperationException("Local editing is independent of permissions");
                if (page is PageGiveWeapon && (fields.ContainsKey("Level") || fields.ContainsKey("Refine")))
                    throw new InvalidOperationException("Open-Shen weapon fields");
                if (page is PageAvatar && fields.ContainsKey("Skill"))
                    throw new InvalidOperationException("Open-Shen talent field");
                if (page is PageAchievement && Generate.Visibility == Visibility.Visible)
                    throw new InvalidOperationException("Open-Shen achievement action");
            }
            form.SelectPage(initial);
            Console.WriteLine($"{expected} · {pages.Length} WPF pages opened with unchanged preview, queue and session");
        }
    }
}
