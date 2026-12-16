// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunMotionChecks()
        {
            static void Check(bool value, string name)
            {
                if (!value) throw new InvalidOperationException(name);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Motion.Select("System");
            Check(Motion.Enabled == SystemParameters.ClientAreaAnimation, "system motion preference");
            Motion.Select("On");
            form.SelectPage(form.Home);
            OpenAppearance();
            var menu = (Popup)Wallpaper.Tag;
            var frame = (Border)menu.Child;
            Motion.Enter(frame);
            Check(frame.HasAnimatedProperties || frame.RenderTransform is TranslateTransform { HasAnimatedProperties: true }, "motion runs");
            Motion.Select("Off");
            await Task.Delay(300);
            Check(!Motion.Enabled && frame.Opacity == 1 && frame.RenderTransform.Value.IsIdentity, "finish on disable");
            var test = new Border();
            Motion.Enter(test);
            Check(!test.HasAnimatedProperties && test.RenderTransform == Transform.Identity, "reduced motion");
            Motion.Select("On");
            menu.IsOpen = false;
            form.NavigateTo<PageGiveItem>();
            Filter.Text = "201";
            await Task.Delay(300);
            DockBar.Command.Text = "/give 201 x1600";
            Common.OC = null;
            Click(DockBar.Run);
            Check(SignIn.IsVisible && !PageArea.IsVisible && DockBar.Visibility == Visibility.Collapsed, "in-place sign in");
            Click(ReviewAfterConnect);
            Check(Filter.Text == "201" && CatalogView.IsVisible && DockBar.Command.Text == "/give 201 x1600", "keep prepared action");
            // A second invocation should reuse the same center without changing the editor.
            Click(DockBar.Run);
            GoBack();
            Check(CatalogView.IsVisible && Filter.Text == "201", "back from sign-in");
            Motion.Select("System");
            Console.WriteLine("Motion and sign-in checks passed");
        }
    }
}
