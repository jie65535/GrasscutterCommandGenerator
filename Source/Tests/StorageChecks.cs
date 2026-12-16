// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Text;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void RunStorageChecks()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Storage " + detail);
            }

            var folder = Path.Combine(Path.GetTempPath(), "GcStorage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var file = Path.Combine(folder, "预设.json");
                var neighbor = file + ".tmp";
                File.WriteAllText(neighbor, "unrelated");
                var doc = new EditorFile();
                Check(!doc.Conflicts(file), "new document");
                doc.Save(file, "草稿");
                Check(File.ReadAllBytes(file).SequenceEqual(new UTF8Encoding(false).GetBytes("草稿")) &&
                    !doc.Conflicts(file), "UTF-8 without BOM");

                bool failed = false;
                try { doc.Save(file, new string('a', 8192) + "\uD800"); }
                catch (EncoderFallbackException) { failed = true; }
                Check(failed && File.ReadAllText(file) == "草稿" && !doc.Conflicts(file), "encoding failure preserves original");
                failed = false;
                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { doc.Save(file, "not committed"); }
                    catch (IOException) { failed = true; }
                    catch (UnauthorizedAccessException) { failed = true; }
                }
                Check(failed && File.ReadAllText(file) == "草稿" && !doc.Conflicts(file), "locked destination");
                Check(File.ReadAllText(neighbor) == "unrelated" && Directory.GetFiles(folder).Length == 2,
                    "no stale temp or overwritten neighbor");

                AtomicFile.WriteText(file, "外部修改", Encoding.Unicode, file + ".bak");
                Check(File.ReadAllText(file + ".bak") == "草稿" && File.ReadAllText(file) == "外部修改" &&
                    File.ReadAllBytes(file).Take(2).SequenceEqual(Encoding.Unicode.GetPreamble()), "backup and encoding");
                Check(doc.Conflicts(file) && doc.Conflicts(neighbor), "external change or unrelated destination");
                File.Delete(file);
                Check(doc.Conflicts(file), "removed source");

                // Keep the editors detached. Their Loaded handlers would read the last real document.
                var clean = Path.Combine(folder, "Shop.json");
                File.WriteAllText(clean, "[  ]\r\n", new UTF8Encoding(true));
                File.SetLastWriteTimeUtc(clean, DateTime.UtcNow.AddDays(-1));
                var written = File.GetLastWriteTimeUtc(clean);
                var bytes = File.ReadAllBytes(clean);
                File.WriteAllText(clean + ".bak", "last good version");
                using (var shop = new ShopStudio()) shop.CheckCleanSave(clean);
                using (var drops = new DropStudio()) drops.CheckCleanSave(clean);
                using (var activity = new ActivityStudio()) activity.CheckCleanSave(clean);
                using (var gacha = new GachaStudio())
                {
                    gacha.CheckCleanSave(clean);
                    Check(File.GetLastWriteTimeUtc(clean) == written && File.ReadAllBytes(clean).SequenceEqual(bytes) &&
                        File.ReadAllText(clean + ".bak") == "last good version", "unchanged file and backup");
                    File.WriteAllText(clean, "[]");
                    gacha.CheckChangedBanner();
                    Check(File.ReadAllText(clean) == "[]", "externally changed banner file");
                    File.Delete(clean);
                    gacha.CheckChangedBanner(true);
                    Check(!File.Exists(clean), "deleted banner file");
                }

                var commands = PageCustomCommands.ReadImport("A\r\n/one\r\nB\r\n/two");
                Check(commands.Count == 2 && commands[1].Command == "/two", "command pairs without a final newline");
                foreach (var bad in new[] { "", "A\n/one\nB", "A\n\nB\n/two", "A\n/one\nA\n/two" })
                {
                    bool rejected = false;
                    try { commands = PageCustomCommands.ReadImport(bad); }
                    catch (InvalidDataException) { rejected = true; }
                    Check(rejected && commands.Count == 2 && commands[0].Name == "A", "invalid command import");
                }

                // Use detached pages so the rest of the live workbench remains open.
                using var library = new PageCustomCommands();
                using var mail = new PageMail();
                var closing = new BasePage[] { library, mail };
                library.SaveEntry(null, "new", "/two");
                mail.Controls.Find("TxtMailSender", true).Single().Text = "after-lock";
                var settings = Settings.Default;
                var previous = (settings.AutoCopy, settings.DefaultMailSender, settings.ModernSize,
                    settings.MainFormSize, settings.MainFormLocation, settings.NavContainerSplitterDistance);
                var path = Common.GetAppDataFile("CustomCommands.txt");
                const string original = "old\n/one\n";
                Check(!File.Exists(path), "isolated command library");
                try
                {
                    File.WriteAllText(path, original);
                    settings.AutoCopy = !form.AutoCopy;
                    using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        var failures = form.SaveOnClose(closing);
                        Check(failures.Count == 1 && failures[0].Contains(library.Text) &&
                            failures[0].Contains(UiText.Drops.Unsaved), "identify only the locked page");
                    }
                    Check(File.ReadAllText(path) == original, "locked command library preserved");
                    var provider = settings.Providers.OfType<FixtureSettingsProvider>().Single();
                    var saved = provider.GetPropertyValues(settings.Context, settings.Properties);
                    Check((string)saved[nameof(Settings.DefaultMailSender)].PropertyValue == "after-lock" &&
                        (bool)saved[nameof(Settings.AutoCopy)].PropertyValue == form.AutoCopy &&
                        settings.AutoCopy == form.AutoCopy, "later page and global settings saved after a page failed");
                    Check(form.SaveOnClose(closing).Count == 0 && File.ReadAllText(path).Contains("/two"),
                        "unlocked command library saved without a warning");
                }
                finally
                {
                    File.Delete(path);
                    (settings.AutoCopy, settings.DefaultMailSender, settings.ModernSize, settings.MainFormSize,
                        settings.MainFormLocation, settings.NavContainerSplitterDistance) = previous;
                    settings.Save();
                }

                const string json = "[{\"shopId\":17,\"extra\":42,\"items\":[]}]";
                var store = ShopImport.Parse("Shop.json", json);
                Check(store.Stores.Count == 1 && (int)store.Originals[17]["extra"] == 42, "shop metadata");
                foreach (var bad in new[] { "broken", "header\ntruncated", "[{}]", "[{\"shopId\":1,\"items\":[]},{\"shopId\":1,\"items\":[]}]" })
                {
                    bool rejected = false;
                    try { store = ShopImport.Parse("Shop.json", bad); }
                    catch (InvalidDataException) { rejected = true; }
                    catch (ArgumentException) { rejected = true; }
                    Check(rejected && store.Stores.ContainsKey(17), "failed read keeps the last valid shop");
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
            Console.WriteLine("Isolated storage checks passed");
        }
    }

    internal partial class ShopStudio
    {
        internal void CheckCleanSave(string fixture)
        {
            doc = Document.Read(fixture);
            if (!Save(false) || Status.Text != UiText.Editors.FileUnchanged)
                throw new InvalidOperationException("Clean shop save");
        }
    }

    internal partial class DropStudio
    {
        internal void CheckCleanSave(string fixture)
        {
            path = fixture;
            file = DropStudioFile.Read(path);
            if (!SaveFile(false) || Status.Text != UiText.Editors.FileUnchanged)
                throw new InvalidOperationException("Clean drop save");
        }
    }

    internal partial class ActivityStudio
    {
        internal void CheckCleanSave(string fixture)
        {
            path = fixture;
            original = File.ReadAllText(path);
            if (!Write(false) || Status.Text != UiText.Editors.FileUnchanged)
                throw new InvalidOperationException("Clean activity save");
        }
    }

    internal partial class GachaStudio
    {
        internal void CheckCleanSave(string fixture)
        {
            originalFile = fixture;
            originalText = File.ReadAllText(fixture);
            if (!Save(fixture) || Status.Text != UiText.Editors.FileUnchanged)
                throw new InvalidOperationException("Clean banner save");
        }

        internal void CheckChangedBanner(bool edited = false)
        {
            dirty = edited;
            if (Save(originalFile) || dirty != edited || Status.Text != UiText.Editors.FileChangedOnDiskSaveAsA)
                throw new InvalidOperationException("Externally changed banner file");
        }
    }
}
