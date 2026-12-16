// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using GrasscutterTools.Localization;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void CheckClassicUpdate(ReleaseDownload release)
        {
            using var home = new PageHome();
            var link = home.Controls["LnkNewVersion"];
            home.Updates.Offer(release);
            var previous = LocalizationService.Language;
            try
            {
                foreach (var language in MultiLanguage.Languages)
                {
                    LocalizationService.Apply(CultureInfo.GetCultureInfo(language));
                    MultiLanguage.LoadLanguage(home, typeof(PageHome));
                    home.SyncLanguage();
                    if (!link.Visible || link.Text != home.Updates.Label)
                        throw new InvalidOperationException("Classic update link after switching to " + language);
                }
                home.Updates.Offer(null);
                home.SyncLanguage();
                if (link.Visible) throw new InvalidOperationException("Unexpected classic update link");
            }
            finally { LocalizationService.Apply(previous); }
        }
    }
}
