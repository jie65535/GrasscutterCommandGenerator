// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal static void RunTeleportPreviewChecks()
        {
            var original = CultureInfo.CurrentUICulture;
            try
            {
                foreach (var (language, current, scene, relative, mixed) in new[]
                {
                    ("zh-CN", "当前场景", "场景", "相对坐标", "混合坐标"),
                    ("zh-TW", "目前場景", "場景", "相對座標", "混合座標"),
                    ("en-US", "Current scene", "Scene", "Relative coordinates", "Mixed coordinates"),
                    ("ru-RU", "Текущая сцена", "Сцена", "Относительные координаты", "Смешанные координаты")
                })
                {
                    Localization.LocalizationService.Apply(CultureInfo.GetCultureInfo(language));
                    var labels = new CommandLabels();
                    var caption = new ActionCaption();

                    void Check(bool ok, string detail)
                    {
                        if (!ok) throw new InvalidOperationException($"Teleport preview {language} · {detail}");
                    }

                    string Preview(string text, params string[] parts)
                    {
                        string result = CommandPreview.Friendly(text, labels);
                        string status = CommandPreview.Describe(text, labels);
                        Check(result != null && CommandPreview.FriendlyDetails(text, labels) == result &&
                            Equals(caption.Convert(text, typeof(string), null, CultureInfo.CurrentUICulture), result), text);
                        foreach (string part in parts)
                            Check(result.Contains(part) && status.Contains(part), text + " · " + part);
                        return result;
                    }

                    // A final coordinate matching a known scene is still Z.
                    const string local = "/tp 400 0 3 @00123";
                    string here = Preview(local, current, "X=400", "Y=0", "Z=3", "UID 00123");
                    Check(!here.Contains("#3"), "no inferred scene");
                    string target = scene + " #3";
                    string there = Preview("/tp 400 0 0 3", target, GameData.Scenes[3], "X=400", "Y=0", "Z=0");
                    Check(!there.Contains(current) && !there.Contains("UID"), "explicit scene, no inferred player");
                    const string cross = "TP ~-2.50 +4 ~ 3 @456";
                    Preview(cross, target, GameData.Scenes[3], "X=~-2.50", "Y=+4", "Z=~", mixed, "UID 456");
                    Preview("/tp ~ ~100 ~", current, "X=~", "Y=~100", "Z=~", relative);
                    Check(!Preview("/scene 3", target, GameData.Scenes[3]).Contains("X="), "no invented coordinates");

                    string batch = local + " | " + cross;
                    string summary = CommandPreview.Friendly(batch, labels);
                    string details = CommandPreview.FriendlyDetails(batch, labels);
                    Check(summary.Contains(labels.MixedTargets) && summary.Contains(current) && summary.Contains(target) &&
                        details.Contains(here) && details.Contains("UID 456") && details.Contains("X=~-2.50"), "mixed targets");

                    const string unknown = "/tp 1 2 3 2147483647 @123";
                    Check(CommandPreview.Describe(unknown, labels).Contains(scene + " #2147483647"), "unknown scene ID");
                    foreach (var raw in new[] { unknown, "/tp 1 2", "/tp ~bad 1 2", "/tp 1 2 3 extra", "/tp 1 2 3 @x",
                        "/tp 1 2 3 4 5", local + " | /tp 1 2" })
                        Check(CommandPreview.Friendly(raw, labels) == null && CommandPreview.FriendlyDetails(raw, labels) == null &&
                            Equals(caption.Convert(raw, typeof(string), null, CultureInfo.CurrentUICulture), raw), "retain " + raw);
                }
            }
            finally { Localization.LocalizationService.Apply(original); }
            Console.WriteLine("Teleport preview checks passed");
        }
    }
}
