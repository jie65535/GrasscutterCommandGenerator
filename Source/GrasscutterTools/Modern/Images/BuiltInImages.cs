// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Concurrent;
using System.Windows.Media.Imaging;

namespace GrasscutterTools.Modern
{
    internal static class BuiltInImages
    {
        private const string Root = "pack://application:,,,/GrasscutterTools;component/Resources/Images/";
        private static readonly ConcurrentDictionary<string, BitmapImage> Icons = new();

        // Keep full-size backgrounds out of the icon cache. Settings decodes smaller previews.
        internal static Uri Background(string name) => new(Root + "Backgrounds/" + name + ".jpg");

        internal static BitmapImage Catalog(string name) => Icon("Catalog/" + name);

        internal static BitmapImage Element(Game.AvatarElement element) => Icon("Elements/" + element);

        internal static BitmapImage ElementForAvatar(int id)
        {
            var element = Game.AvatarTags.Element(id);
            return element == Game.AvatarElement.Unknown ? null : Element(element);
        }

        // Slot IDs follow the game data, independently of the visual equipment order.
        private static readonly string[] Slots = { "Goblet", "Feather", "Circlet", "Flower", "Sands" };
        internal static BitmapImage Artifact(int slot) =>
            slot >= 1 && slot <= Slots.Length ? Icon("ArtifactSlots/" + Slots[slot - 1]) : null;

        private static BitmapImage Icon(string path) => Icons.GetOrAdd(path, key =>
        {
            var image = new BitmapImage(new Uri(Root + key + ".png"));
            image.Freeze();
            return image;
        });
    }
}
