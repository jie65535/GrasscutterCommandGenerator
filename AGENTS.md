# Working on Grasscutter Tools

GcTools is a Windows GM tool built with C# 11 and .NET Framework 4.8. WinForms hosts both the default WPF workbench and the classic interface. Players typically connect to a server and run actions directly. Describe what an action does, who it affects and how to recover if it fails. Keep command syntax optional for routine tasks.

## Build and verify

Use a Visual Studio 2022 Developer Command Prompt on Windows with the .NET desktop workload and .NET Framework 4.8 developer pack. Run these commands from the repository root.

```bat
msbuild Source/GrasscutterTools.sln /restore /t:Build /p:Configuration=Release
Source\GrasscutterTools\bin\Release\GrasscutterTools.exe -version
msbuild Source/Tests/ReleaseResources.proj
msbuild Source/Tests/Workbench.proj /p:Configuration=Release
```

- Run the Release build before `ReleaseResources.proj`. It compares the embedded UI strings with the source files, with language fallback disabled.
- `Workbench.proj` builds a separate test executable. It exercises real controls in an offscreen window with isolated settings, fixtures and loopback services. Use this harness for automated checks. Launching the regular app can restore a saved connection.
- To discover tests, append `/p:Checks=list` to the last command. Use `/p:Checks=controls+search` for selected groups. Omitting `/p:Configuration=Release` runs the Debug configuration.
- Put regression checks in `Source/Tests/*Checks.cs` and register them in `Source/Tests/WorkbenchChecks.cs`. For layout review, set `GCT_VISUAL_REVIEW=all` for one run of `Source/GrasscutterTools/bin/WorkbenchReleaseChecks/GrasscutterTools.exe`. It writes four-language screenshots in two window sizes to the adjacent `Review/` directory.
- For manual checks, launch the app with `-modern` or `-classic`. Distinguish simulated replies from results verified on a game server.

## Find the right code

Paths below are relative to `Source/GrasscutterTools/`.

| Change | Start here |
| --- | --- |
| Startup, command line, preferences and DPI | `Program.cs`, `Core/Storage/SettingsRecovery.cs`, `Core/WindowPlacement.cs` |
| Page registration and switching interfaces | `Forms/FormMain.cs`, `Forms/FormMain.Modern.cs`, `Modern/Workbench.xaml.cs` |
| Classic pages and shared form adapters | `Pages/BasePage.cs`, `Modern/Pages/PageEditor.cs`, `Modern/Pages/PageLayouts.cs` |
| WPF controls, styles and motion | `Modern/Controls/` and the dictionaries merged in `Modern/Workbench.xaml` |
| Search, lists and icons | `Core/Search/CatalogIndex.cs`, `Modern/Catalog/`, `Modern/Images/` |
| Login and server adapters | `Modern/Connection/`, `OpenCommand/OpenCommandAPI.cs`, `Modern/OpenShen/` |
| Operations, targeting and replies | `Modern/Commands/`, `Servers/`, `Core/Operations/CommandBatch.cs` |
| Data editors and persistence | `Modern/Editors/`, `Forms/`, `Core/Storage/` |

Keep validation and game rules independent of controls when both interfaces use them. The player page illustrates how to split state in `Core/Player/` from the WPF view and view model in `Presentation/Features/Player/`. Follow the existing pattern for the feature you are editing.

## Preserve execution semantics

- Grasscutter and LunaGC use OpenCommand. Open-Shen has a separate gRPC adapter and supports a subset of shared actions. Check the selected server's capabilities before offering an action.
- Route generated actions through `Modern/Commands/GameOperation.cs` and `Servers/OperationTarget.cs`. A signed-in player takes precedence over the saved console UID. Preserve explicit targets and the origin of offline drafts.
- Keep previews, hotkeys and timers bound to the intended session. If the user changes accounts or servers, pending work must not run against the new connection.
- A timeout can occur after the server has acted. Keep unconfirmed requests separate from unsent requests in `Modern/Commands/ExecutionReceipt.cs`. Only include unsent items in a recovery draft.
- Changing language or switching layouts can rebuild the workbench. Preserve the queue, receipts and active identity without replaying commands. Dispose view subscriptions and stop view timers on teardown.
- Validate imports before replacing editor state. Use `Core/Storage/AtomicFile.cs` and `Core/Storage/EditorFile.cs` for file updates. Saving a file and applying it on the server are separate operations.

## Localization and resources

- WPF strings live in `Localization/Resources/`. See `Localization/LocalizationService.cs` for runtime language changes. The unsuffixed file contains Simplified Chinese. Update the matching `.zh-TW.resx`, `.en-US.resx` and `.ru-RU.resx` together. Keep keys and format arguments aligned. The build generates `UiText.g.cs` under `obj/`.
- Classic UI strings live in page, form and `Properties/Resources*.resx` files. Use stable IDs for program logic. Check long translations, keyboard focus, scrolling and both motion settings when changing shared controls.
- Game tables live under `Resources/{zh-cn,zh-tw,en-us,ru-ru}/`. Run `python Tools/update_resources.py --source PATH` from the repository root to preview game table updates. See `Tools/README.md` for writing and testing them. Review generated changes separately from UI translations.
- Keep artwork in `Resources/Images/`, the icon index and thumbnails in `Resources/Icons/`, and search data in `Resources/Search/`. Check the repository-level `Tools/` directory for generators. Preserve data sources and license notices. Some Markdown files are embedded in the executable.
- Check `GrasscutterTools.csproj` when adding or moving files. WPF pages and several source trees use wildcards. Many classic files and embedded resources have explicit entries. Check pack URIs and logical resource names after moves.

## Contribution conventions

Follow [Source/.editorconfig](Source/.editorconfig). Keep existing copyright notices. Use the configured SPDX header in new modules and document non-obvious contracts with concise XML comments. Avoid editing generated designer output by hand.

Use GcTools or Grasscutter Tools in public copy. Avoid naming the game in project descriptions. Preserve upstream names in credits and game data. Keep the four READMEs aligned when changing user instructions. Keep credentials, local configuration, raw exports, test captures and build products out of commits.
