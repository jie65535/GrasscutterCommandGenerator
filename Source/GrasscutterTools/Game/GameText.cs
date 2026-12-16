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
    /// <summary>Reads the current language's tables directly from the embedded zip.</summary>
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

        internal string ReadTravel(string name) => ReadEntry("Resources/Travel/" + name + ".tsv");

        internal string ReadEquipmentBuilds() => ReadEntry("Resources/CharacterBuilder/foxievi-7.1.json");
        internal string ReadBuilds() => ReadEntry("Resources/CharacterBuilder/builds.json");
        internal string ReadTeams() => ReadEntry("Resources/Teams.json");

        private string ReadEntry(string path)
        {
            var entry = archive.GetEntry(path) ?? archive.GetEntry(path.Replace('/', '\\'))
                ?? throw new InvalidDataException(path);
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8, true, 16384);
            return reader.ReadToEnd();
        }

        public void Dispose() => archive.Dispose();
    }
}
