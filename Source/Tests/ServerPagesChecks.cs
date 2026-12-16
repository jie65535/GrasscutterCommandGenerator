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
            foreach (var page in pages)
            {
                form.SelectPage(page);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                UpdateLayout();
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
                bool unavailable = page is PageMail or PageManagement or PageTasks or PageHotKey or PageSceneTag
                    or PageSetProp or PageSpawn or PageGiveArtifact or PageCustomCommands;
                if (ServerHint.IsVisible != (expected == ServerFamily.OpenShen && unavailable))
                    throw new InvalidOperationException($"Incorrect capability hint on {expected} {page.Name}");
                if (expected != ServerFamily.OpenShen) continue;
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
