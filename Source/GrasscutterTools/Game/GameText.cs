// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Game
{
    /// <summary>Reads shared and localized tables from the embedded zip. Dispose readers before the archive.</summary>
    internal sealed class GameText : IDisposable
    {
        private readonly ZipArchive archive;
        private readonly string folder;

        internal GameText()
        {
            var culture = Resources.Culture ?? CultureInfo.CurrentUICulture;
            var language = Localization.LocalizationService.Resolve(null, culture).Name.ToLowerInvariant();
            folder = "Resources/" + language + "/";
            archive = new ZipArchive(typeof(GameText).Assembly.GetManifestResourceStream("GrasscutterTools.GameText"), ZipArchiveMode.Read);
        }

        internal string Read(string name) => ReadEntry(folder + name + ".txt");

        // Both Chinese locales share one table. Russian uses the English weather profiles.
        internal string ReadWeather() => ReadEntry(folder.StartsWith("Resources/zh-", StringComparison.Ordinal)
            ? "Resources/zh-cn/Weather.txt" : "Resources/en-us/Weather.txt");

        internal string ReadSceneTags() => ReadEntry("Resources/SceneTag.txt");
        internal StreamReader OpenIconIndex() => OpenEntry("Resources/Icons/IconIndex.txt");
        internal StreamReader OpenPinyin() => OpenEntry("Resources/Search/Pinyin.txt");
        internal string ReadWishHistory() => ReadEntry("Resources/Gacha/WishHistory.json");

        internal static string ReadDefaultBanners()
        {
            using var tables = new GameText();
            return tables.ReadEntry("Resources/Banners.json");
        }

        internal string ReadTravel(string name) => ReadEntry("Resources/Travel/" + name + ".tsv");

        internal string ReadEquipmentBuilds() => ReadEntry("Resources/CharacterBuilder/foxievi-7.1.json");
        internal string ReadBuilds() => ReadEntry("Resources/CharacterBuilder/builds.json");
        internal string ReadTeams() => ReadEntry("Resources/Teams.json");

        private StreamReader OpenEntry(string path)
        {
            var entry = archive.GetEntry(path) ?? archive.GetEntry(path.Replace('/', '\\'))
                ?? throw new InvalidDataException(path);
            return new StreamReader(entry.Open(), Encoding.UTF8, true, 16384);
        }

        private string ReadEntry(string path)
        {
            using var reader = OpenEntry(path);
            return reader.ReadToEnd();
        }

        public void Dispose() => archive.Dispose();
    }
}
