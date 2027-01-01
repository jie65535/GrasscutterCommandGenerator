// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using GrasscutterTools.Modern;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;
using Application = System.Windows.Forms.Application;

namespace GrasscutterTools.Forms
{
    internal partial class FormMain
    {
        [STAThread]
        private static void Main()
        {
            RuntimeHelpers.RunClassConstructor(typeof(Program).TypeHandle);
            HighDPIUtil.SetDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (_, e) => Fail(e.Exception);

            // Never use a player's preferences or command library in a UI test.
            FixtureSettingsProvider.CheckIsolation();
            var folder = Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "Fixture", Guid.NewGuid().ToString("N")));
            typeof(Common).GetField("<AppDataFolder>k__BackingField", BindingFlags.NonPublic | BindingFlags.Static)
                .SetValue(null, folder.FullName);
            File.WriteAllText(Common.GetAppDataFile("Catalog.json"), "{\"Online\":false}");
            Settings.Default.IsUpgraded = true;
            Settings.Default.AutoStartProxy = false;
            Settings.Default.IsHotkeyEenabled = false;
            Settings.Default.AutoCopy = false;
            Settings.Default.WindowOpacity = 5; // Previous minimum.
            MultiLanguage.SetDefaultLanguage("zh-CN");
            var main = new FormMain
            {
                StartupLayout = true,
                ShowInTaskbar = false,
                StartPosition = System.Windows.Forms.FormStartPosition.Manual,
                WindowState = System.Windows.Forms.FormWindowState.Normal
            };
            // Exercise the real HWND and layout without flashing rapidly changing pages on a player's desktop.
            var desktop = System.Windows.Forms.SystemInformation.VirtualScreen;
            main.LocationChanged += (_, _) =>
            {
                if (desktop.IntersectsWith(main.Bounds))
                    main.Location = new System.Drawing.Point(desktop.Left - main.Width - 2048, desktop.Top);
            };
            main.Load += (_, _) => main.Location = new System.Drawing.Point(desktop.Left - main.Width - 2048, desktop.Top);
            main.Shown += async (_, _) =>
            {
                try
                {
                    if (desktop.IntersectsWith(main.Bounds))
                        throw new InvalidOperationException("Workbench fixture must run off screen");
                    Common.OC = null;
                    if (Math.Abs(main.Opacity - 0.30) > 0.001)
                        throw new InvalidOperationException("Minimum restored opacity");
                    if (int.TryParse(Environment.GetEnvironmentVariable("GCT_SOAK_ROUNDS"), out int rounds) && rounds > 0)
                        await main.ExerciseLifetime(rounds);
                    else if (Environment.GetEnvironmentVariable("GCT_VISUAL_REVIEW") is string review)
                        await main.ReviewPages(review);
                    else
                        await main.workbench.RunChecks();
                    try { folder.Delete(true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    Console.WriteLine("Workbench checks passed");
                    Environment.Exit(0);
                }
                catch (Exception e) { Fail(e); }
            };
            Application.Run(main);
        }

        private static void Fail(Exception error)
        {
            Console.Error.WriteLine(error);
            Environment.Exit(1);
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        // Both group names and individual check names can be passed to /p:Checks=A+B.
        internal async Task RunChecks()
        {
            var checks = new List<(string Group, string Name, Func<Task> Execute)>();
            void Add(string group, Func<Task> run, string name = null) =>
                checks.Add((group, name ?? run.Method.Name, run));
            void Sync(string group, Action run) =>
                Add(group, () => { run(); return Task.CompletedTask; }, run.Method.Name);

            Add("startup", RunConnectionStartupChecks);
            Sync("startup", RunCommandLineChecks);
            Sync("startup", RunWindowPlacementChecks);
            Add("startup", RunFirstFrameChecks);
            Add("startup", RunHomeChecks);
            Add("workflow", RunWorkflowChecks);
            Sync("catalog", RunInventoryChecks);
            Sync("catalog", RunGameResourceChecks);
            Add("catalog", RunFullQuestCatalogChecks);
            Add("catalog", RunQuestActionChecks);
            Add("catalog", RunArtifactChecks);
            Sync("catalog", RunArtifactRollChecks);
            Add("editors", RunGachaChecks);
            Sync("editors", RunDropChecks);
            Add("server", RunConnectionChecks);
            Add("server", RunAstaChecks);
            Sync("workflow", RunConvenienceChecks);
            Add("server", RunShenChecks);
            Add("server", RunShenBannerChecks);
            Add("server", RunShenTlsChecks);
            Add("server", RunPluginChecks);
            Add("server", RunLocalServerChecks);
            Add("controls", RunDateChecks);
            Add("pages", RunTaskIntervalChecks);
            Add("pages", RunSpawnFeedbackChecks);
            Add("search", RunSpawnSearchChecks);
            Sync("preview", RunTeleportPreviewChecks);
            Sync("preview", RunShenActionChecks);
            Sync("preview", RunShenDiscoveryChecks);
            Sync("preview", RunShenCommandChecks);
            Sync("preview", RunShenPreviewChecks);
            Sync("preview", RunAvatarIdChecks);
            Add("controls", RunNavigationChecks);
            Add("controls", RunPointerChecks);
            Add("pages", RunManagementChecks);
            Add("pages", RunWeatherTimeChecks);
            Add("pages", RunSceneLayoutChecks);
            Sync("pages", PageSceneTag.RunSceneTagChecks);
            Add("search", RunDungeonSearchChecks);
            Add("search", RunCatalogIndexChecks);
            Add("search", RunCatalogIdentityChecks);
            Add("catalog", RunIconLifetimeChecks);
            Sync("catalog", RunBuiltInImageChecks);
            Add("pages", RunOpenStateChecks);
            Add("controls", RunTextFieldChecks);
            Add("controls", RunHotKeyChecks);
            Add("controls", RunSettingsChecks);
            Add("controls", RunServerDirectoryChecks);
            Add("controls", RunServerOptionsChecks);
            Add("motion", RunMotionChecks);
            Add("controls", RunInteractionChecks);
            Add("catalog", RunCatalogFeedbackChecks);
            Add("catalog", CheckAvatarFilters);
            Sync("storage", CheckTeamData);
            Sync("preview", CheckTeamCommands);
            Add("pages", CheckTeamStudio);
            Add("server", RunVerificationWaitChecks);
            Add("motion", RunChoiceMotionChecks);
            Add("motion", RunScrollTrackChecks);
            Add("motion", RunScrollMotionChecks);
            Add("controls", RunTouchScrollChecks);
            Add("controls", RunRowActivationChecks);
            Sync("editors", RunStudioFilterChecks);
            Add("pages", RunLandmarkPageChecks);
            Add("updates", RunReleaseDownloadChecks);
            Add("editors", RunStudioLayoutChecks);
            Add("controls", RunSurfaceChecks);
            Add("controls", RunPopupChecks);
            Add("controls", RunPendingFeedbackChecks);
            Add("editors", LoadoutStudio.CheckReview);
            Add("workflow", RunPersistenceChecks);
            Add("pipeline", OperationPipelineChecks.RunAsync, "OperationPipeline");
            Sync("pages", RunPlayerChecks);
            Sync("storage", RunStorageChecks);
            Sync("storage", RunSettingsRecoveryChecks);
            // Changing the language can rebuild the workbench. Always run it last.
            Add("localization", RunLocalizationChecks);
            Add("localization", RunLanguageLayoutChecks);

            var filter = Environment.GetEnvironmentVariable("GCT_WORKBENCH_CHECKS") ?? "";
            var selected = new HashSet<string>(filter.Split(new[] { '+', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries),
                StringComparer.OrdinalIgnoreCase);
            if (selected.SetEquals(new[] { "list" }))
            {
                foreach (var group in checks.GroupBy(test => test.Group))
                    Console.WriteLine(group.Key + "    " + string.Join(", ", group.Select(test => test.Name)));
                return;
            }

            foreach (var key in selected)
                if (!checks.Any(test => key.Equals(test.Group, StringComparison.OrdinalIgnoreCase) ||
                    key.Equals(test.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException($"Unknown check or group '{key}'. See /p:Checks=list.");

            var total = Stopwatch.StartNew();
            int count = 0;
            foreach (var test in checks)
            {
                if (selected.Count != 0 && !selected.Contains(test.Group) && !selected.Contains(test.Name)) continue;
                Console.WriteLine($"[{test.Group}] {test.Name} started");
                var timer = Stopwatch.StartNew();
                try { await test.Execute(); }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"{test.Name} failed after {timer.ElapsedMilliseconds} ms", ex);
                }
                Console.WriteLine($"[{test.Group}] {test.Name} passed in {timer.ElapsedMilliseconds} ms");
                count++;
            }
            Console.WriteLine($"{count} checks passed in {total.ElapsedMilliseconds} ms");
        }

        private static void CheckWorkflow(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
        }

        private async Task RunWorkflowChecks()
        {
            void Click(System.Windows.Controls.Button button) =>
                button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Settings.Default.IsIncludeUID = true;
            Settings.Default.Uid = 10001;
            ((PageQuest)form.Pages[nameof(PageQuest)]).AddAndFinish(100000);
            CheckWorkflow(form.CommandText == "/quest add 100000 @10001 | /quest finish 100000 @10001", "Quest targets");
            ((PageAchievement)form.Pages[nameof(PageAchievement)]).GenerateAchievement(new[] { 80001, 80002 }, "/achievement grant");
            CheckWorkflow(form.CommandText == "/achievement grant 80001 @10001 | /achievement grant 80002 @10001", "Achievement targets");
            CheckWorkflow(CommandPreview.Describe(form.CommandText, new CommandLabels()).Contains("UID 10001"), "Batch preview");

            var actionLabels = new CommandLabels();
            const string mixed = "/give 201 x1600 lv1 @10001 | /give 202 x50 @10002";
            DockBar.Command.Text = mixed;
            CheckWorkflow(DockBar.Command.Visibility == Visibility.Collapsed &&
                DockBar.ActionText.Text.Contains(actionLabels.MixedTargets), "Preview warns about mixed targets");
            Click(DockBar.PreviewAction);
            CheckWorkflow(DockBar.Details.Text.Contains("原石 × 1600") && DockBar.Details.Text.Contains("摩拉 × 50")
                && DockBar.Details.Text.Contains("UID 10002"), "Action details");
            Click(DockBar.EditRaw);
            CheckWorkflow(DockBar.Command.Visibility == Visibility.Visible && form.CommandText == mixed, "Edit original");
            Click(DockBar.EditRaw);
            CheckWorkflow(form.CommandText == mixed && !form.CommandQueue.Any(), "Review never modifies input or queue");
            DockBar.Command.Text = mixed + " | /unknown abc";
            CheckWorkflow(DockBar.ActionText.Text == form.CommandText &&
                CommandPreview.Friendly("/give 201 x1 extra", actionLabels) == null, "Unknown arguments stay visible");
            CheckWorkflow(CommandPreview.Friendly("/tp ~ ~100 ~", actionLabels)?.Contains("100") == true,
                "Relative movement");
            DockBar.SetBusy(true);
            DockBar.Command.Text = mixed;
            CheckWorkflow(!DockBar.Run.IsEnabled, "New selection while busy");
            DockBar.SetBusy(false);
            Click(DockBar.Clear);
            CheckWorkflow(!DockBar.Run.IsEnabled && form.CommandText == "", "Clear pending action");

            DockBar.Command.Text = "/give 201 x1";
            Click(DockBar.Add);
            Click(DockBar.Apply);
            form.CommandQueue[0].Text = "/give 201 x5";
            CheckWorkflow(!DockBar.CanInvokeCurrent(), "Stale queue");
            Click(DockBar.SyncQueue);
            CheckWorkflow(DockBar.CanInvokeCurrent() && form.CommandText == "/give 201 x5", "Queue sync");

            form.SelectPage(form.Pages[nameof(PageCustomCommands)]);
            var library = (CommandLibrary)EditorSlot.Content;
            Click(library.Create);
            library.Draft.Text = "/give 201 x17";
            library.Draft.Focus();
            library.Draft.CaretIndex = 4;
            Search();
            GoBack();
            CheckWorkflow(EditorSlot.Content == library && library.Draft.Text == "/give 201 x17" && library.Draft.CaretIndex == 4, "Draft recovery");

            Search();
            await searchIndexReady;
            foreach (string term in new[] { "sllh", "linghua", "Ayaka", "神里绫华", "1002" })
            {
                Filter.Text = term;
                CheckWorkflow(selectedEntry?.Key == "Avatar/1002", "First match for " + term);
            }
            QueueSelection();
            CheckWorkflow(form.CommandText == "/give 201 x5" && form.CommandQueue.Last().Text.EndsWith("@10001"), "Queue without replacing input");
            foreach (var term in new[] { "深入狼之殿", "秘境 1", "domain 1", "Dungeon 1", "祕境 1", "Подземелье 1" })
            {
                Filter.Text = term;
                CheckWorkflow(selectedEntry?.Key == "Dungeon/1" && SelectionType.Text.Contains("秘境")
                      && Generate.Content.ToString() == "进入秘境", "Domain by name or typed ID " + term);
            }
            CheckWorkflow(form.CollectGenerated(MakeCommand).Single() == "/dungeon 1 @10001", "Domain, not scene");
            Filter.Text = "秘境";
            CheckWorkflow(Results.Items.Cast<Entry>().All(e => e.Kind == "Dungeon" && !e.Name.Contains("(test)")), "Playable domain list");
            CheckWorkflow(DockBar.ReplyText(null).Contains("游戏内确认") && DockBar.ReplyText(" ") == DockBar.ReplyText(null)
                  && DockBar.ReplyText("OK") == "OK" && DockBar.ReplyText("No permission") == "No permission",
                "Empty response is distinct from server feedback");
            Filter.Text = "粉球";
            CheckWorkflow(selectedEntry?.Key == "Item/223", "Nickname");
            fields["Amount"].Input.Text = "12";
            CheckWorkflow(Generate.Content.ToString().Contains("12"), "Quantity feedback");
            var labels = new CommandLabels();
            CheckWorkflow(CommandPreview.Describe("/give 201 x1600 lv1 @10001", labels).Contains("原石 × 1600"), "Item target");
            CheckWorkflow(CommandPreview.Describe("/tp 1 2 3 3", labels).Contains("提瓦特"), "Destination");
            OpenWorldMap();
            CheckWorkflow(selectedEntry?.Id == "3", "Default world");

            var plan = new Loadout { AvatarId = 1002, WeaponId = 11509 };
            for (int slot = 1; slot <= 5; slot++)
                plan.Pieces.Add(new ArtifactBuild { Slot = slot, SetId = 71, Level = 20, Stars = 5 });
            var batch = plan.Commands().Select(Forms.FormMain.WithTarget).ToArray();
            CheckWorkflow(plan.Available && batch.Length == 7 && batch.All(line => line.EndsWith("@10001")), "Complete loadout");

            var details = CommandPreview.FriendlyDetails(string.Join(" | ", batch), labels);
            CheckWorkflow(details?.Split('\n').Length == 7 && details.Contains("UID 10001"), "Loadout action details");

            var community = await CommunityBuilds.Bundled.Value;
            CheckWorkflow(community.Sets.Count == 442 && community.Skipped.Count == 17 &&
                community.Sets.Where(s => s.Weapon == 0).Select(s => s.Avatar).Distinct().Count() == 104, "Bundled CharacterBuilder snapshot");
            CheckWorkflow(community.Skipped.Contains("Nilou / hydrodps") && community.Skipped.Contains("Emilie / dendrosup2"), "Duplicate slots");
            var full = community.Sets.Where(s => s.Weapon != 0).ToList();
            CheckWorkflow(full.Count == 118 && full.Select(s => s.Avatar).Distinct().Count() == 89, "Bundled foxievi builds");
            Console.WriteLine("Combined coverage " + community.Sets.Select(s => s.Avatar).Distinct().Count());
            foreach (var set in community.Sets)
            {
                var gear = new Loadout { AvatarId = set.Avatar, Pieces = set.Pieces, IncludeAvatar = false };
                CheckWorkflow(gear.Available && gear.Pieces.Count == 5, "Available pieces " + set.Name);
                if (set.Weapon != 0)
                {
                    gear.WeaponId = set.Weapon;
                    CheckWorkflow(gear.Available && gear.Commands().Count() == 6, "Weapon and five artifacts " + set.Name);
                    continue;
                }
                var exported = CommunityBuilds.Export(gear, set.Name);
                var roundTrip = CommunityBuilds.Parse(exported).Sets.Single();
                var restored = new Loadout { AvatarId = roundTrip.Avatar, Pieces = roundTrip.Pieces, IncludeAvatar = false };
                CheckWorkflow(roundTrip.Name == set.Name && restored.AvatarId == gear.AvatarId &&
                    restored.Commands().SequenceEqual(gear.Commands()), "Community round trip " + set.Name);
            }
            CheckWorkflow(Game.GameData.Avatars.Ids.All(id => Game.GameData.Weapons.Ids.Contains(LoadoutWeapons.Suggested(id))),
                "Every character has an available weapon");
            CheckWorkflow(LoadoutWeapons.Suggested(1002) == 11509 && LoadoutWeapons.Suggested(-1) == 0, "Weapon suggestions");
            var sample = full.First();
            var wardrobe = new LoadoutStudio(new Loadout { AvatarId = sample.Avatar, IncludeAvatar = false });
            try
            {
                for (int i = 0; i < 200 && !wardrobe.Generate.IsEnabled; i++) await Task.Delay(25);
                var index = wardrobe.Community.Items.Cast<CommunityBuilds.Set>().ToList().FindIndex(x => x.Name == sample.Name);
                CheckWorkflow(index >= 0, "Bundled equipment visible");
                wardrobe.Choices.SelectedIndex = index;
                CheckWorkflow(wardrobe.Preview.Text.Contains(sample.Weapon.ToString()) && wardrobe.Preview.Text.Split('\n').Length == 6,
                    "Equipment without granting character");
            }
            finally { wardrobe.Dispose(); }
            var easy = new LoadoutStudio(new Loadout { AvatarId = 1002 });
            try
            {
                for (int i = 0; i < 200 && !easy.Generate.IsEnabled; i++) await Task.Delay(25);
                CheckWorkflow(easy.Generate.IsEnabled && easy.Choices.SelectedIndex == 0 && easy.Preview.Text.Contains("11509")
                    && easy.Preview.Text.Contains("71544") && easy.Preview.Text.Split('\n').Length == 7, "Quick loadout");
                var initialPreview = easy.Preview.Text;
                var initialName = easy.PlanName.Text;
                easy.PlanName.Text = "Test draft";
                easy.SwitchCharacter(sample.Avatar);
                CheckWorkflow(easy.QuickName.Text == Game.GameData.Avatars[sample.Avatar] &&
                    easy.GiveAvatar.IsChecked == false && !easy.QuickStats.Text.Contains("…"), "Switch without granting");
                easy.SwitchCharacter(1002);
                CheckWorkflow(easy.PlanName.Text == "Test draft" && easy.Preview.Text == initialPreview &&
                    easy.GiveAvatar.IsChecked == true, "Restore character draft");
                easy.PlanName.Text = initialName;
                void Toggle(System.Windows.Controls.CheckBox box)
                {
                    box.IsChecked = box.IsChecked != true;
                    box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                }
                Toggle(easy.GiveAvatar);
                Toggle(easy.GiveWeapon);
                CheckWorkflow(easy.Preview.Text.Split('\n').Length == 5, "Artifacts only");
                Toggle(easy.GivePieces);
                CheckWorkflow(!easy.Generate.IsEnabled && !easy.Queue.IsEnabled, "No empty loadouts");
                Toggle(easy.GivePieces);
                easy.Choices.SelectedIndex = 1;
                CheckWorkflow(easy.Preview.Text.Split('\n').Length == 5 && easy.Preview.Text.Contains("30960"), "Switch artifacts only");
                int count = easy.Weapon.Items.Count;
                Toggle(easy.AllWeapons);
                CheckWorkflow(count < easy.Weapon.Items.Count, "Compatible weapon filter");
            }
            finally { easy.Dispose(); }
        }

        private static void RunArtifactRollChecks()
        {
            var precise = new ArtifactBuild
            {
                SetId = 35, Slot = 4, Stars = 5, Level = 20, MainId = 1,
                Rolls = { new ArtifactBuild.Roll { Id = 501224, Count = 6 } }
            };
            var expectedDamage = ArtifactRolls.Format(46.62m, true);
            CheckWorkflow(LoadoutStats.Detail(precise).Contains(expectedDamage) &&
                LoadoutStats.Review(precise).Contains(expectedDamage) &&
                LoadoutStats.Summary(new[] { precise }).Contains(expectedDamage),
                "Consistent substats from the artifact editor through the loadout review");
        }

        private async Task RunPersistenceChecks()
        {
            var labels = new CommandLabels();
            var community = await CommunityBuilds.Bundled.Value;
            var plan = new Loadout { AvatarId = 1002, WeaponId = 11509 };
            string before = form.CommandText;
            var landmarks = ReadLandmarks();
            CheckWorkflow(landmarks.Count(p => p.Kind != "viewpoint") == 980 && landmarks.Any(p => p.Search.Contains("璃月港")) &&
                landmarks.Any(p => p.Kind == "viewpoint") && landmarks.All(p => p.Point.Valid && p.SceneName != "???"), "Offline landmarks");
            CheckWorkflow(CommandPreview.Friendly("/prop SetOpenState 42", labels).Contains("深境螺旋"), "Open state name");
            CheckWorkflow(CommandPreview.Friendly("/prop UnsetOpenState 321", labels).Contains("#321"), "Custom state");
            CheckWorkflow(CommandPreview.Friendly("/prop towerlevel 12", labels).Contains("深境螺旋") &&
                CommandPreview.Friendly("/prop bplevel 50", labels).Contains("纪行"), "Account levels");
            travelPoints = new();
            var preview = PreviewTravelImport("A /tp 1 2 3 3\nA /tp 9 9 9\n/tp ~ ~10 ~\n/tp 1 2 3 | /give 201", false);
            CheckWorkflow(preview.Additions.Count == 2 && preview.Conflicts.Count == 1 && preview.Invalid.Single() == 4, "Travel import");
            travelPoints = preview.Additions;
            foreach (bool asJson in new[] { true, false })
            {
                var duplicate = PreviewTravelImport(TravelExport(asJson), asJson);
                CheckWorkflow(duplicate.Conflicts.Count == 2 && duplicate.Additions.Count == 0, "Travel round trip");
            }
            CheckWorkflow(form.CommandText == before, "Travel preview leaves command untouched");
            var ayaka = community.Sets.Single(s => s.Avatar == 1002 && s.Name == "blizzard1");
            CheckWorkflow(ayaka.Pieces.Any(p => p.ItemId == 71544) && ayaka.Pieces.All(p => p.SetId == 71), "Trial ID mapping");
            plan.Pieces = ayaka.Pieces;
            var json = CommunityBuilds.Export(plan, ayaka.Name);
            CheckWorkflow(!json.Contains("@10001") && !json.Contains("11509") && !json.Contains("/give"), "No personal settings in exports");
            CheckWorkflow(CommunityBuilds.Parse(json.Replace("71544", "71544 | /give 201")).Sets.Count == 0, "Reject extra commands");
            CheckWorkflow(CommunityBuilds.Parse(json.Replace("71544", "71524")).Sets.Count == 0, "Reject duplicate slots");
            var file = Common.GetAppDataFile("test-builds.json");
            community.Save(file);
            CheckWorkflow(CommunityBuilds.Read(file).Sets.Count == community.Sets.Count, "Community cache reload");
            CheckWorkflow(CommunityBuilds.Merge(community, CommunityBuilds.Parse(json)).Sets.Count == community.Sets.Count, "Merge by character and name");
        }
    }
}
