// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Windows.Media.Imaging;
using ClassicImages = GrasscutterTools.Properties.Resources;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void RunBuiltInImageChecks()
        {
            static void Check(BitmapImage image, string name)
            {
                if (image == null || image.PixelWidth == 0 || image.PixelHeight == 0)
                    throw new InvalidOperationException("Missing WPF image: " + name);
            }

            foreach (var scene in Scenes)
                Check(new BitmapImage(BuiltInImages.Background(scene.File)), scene.File);
            foreach (var name in new[] { "Treasure", "Crown", "Blade", "Island", "Loot" })
                Check(BuiltInImages.Catalog(name), name);
            for (var slot = 1; slot <= 5; slot++)
                Check(BuiltInImages.Artifact(slot), "Artifact slot " + slot);

            // Classic resources are shared across translations through neutral resource fallback.
            foreach (var language in MultiLanguage.Languages)
            {
                var culture = CultureInfo.GetCultureInfo(language);
                foreach (var name in new[] { nameof(ClassicImages.IconGrasscutter),
                    nameof(ClassicImages.ImgIconGrasscutter), nameof(ClassicImages.ImgSupport) })
                    if (ClassicImages.ResourceManager.GetObject(name, culture) == null)
                        throw new InvalidOperationException($"Missing {name} in {culture.Name}");
            }
        }
    }
}
