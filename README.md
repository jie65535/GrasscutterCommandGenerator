<p align="center"><strong>English</strong> · <a href="README_zh-cn.md">简体中文</a> · <a href="README_zh-tw.md">繁體中文</a> · <a href="README_ru-RU.md">Русский</a></p>

<h1 align="center">
  <img src="Doc/Home/Banner.webp" alt="Grasscutter Tools" width="100%">
</h1>

<p align="center"><strong>An open-source GM toolkit for a certain anime game</strong></p>

<p align="center">
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/jie65535/GrasscutterCommandGenerator?style=flat-square"></a>
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/jie65535/GrasscutterCommandGenerator/total?style=flat-square"></a>
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/actions/workflows/build.yml"><img alt="Build" src="https://img.shields.io/github/actions/workflow/status/jie65535/GrasscutterCommandGenerator/build.yml?branch=main&amp;style=flat-square"></a>
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/github/license/jie65535/GrasscutterCommandGenerator?style=flat-square"></a>
  <img alt="Windows" src="https://img.shields.io/badge/platform-Windows-366ea6?style=flat-square">
</p>

<p align="center">
  <strong><a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases/latest">Download</a></strong> · <a href="https://gitee.com/jie65535/GrasscutterCommandGenerator/releases">Gitee mirror</a> · <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases">Release notes</a> · <a href="https://github.com/jie65535/GrasscutterCommandGenerator/issues">Issues</a>
</p>

GcTools (Grasscutter Tools) is a Windows desktop app for players and server hosts. Connect to run actions without memorizing commands, or work offline to prepare commands and edit server files.

![GcTools home screen with search, shortcuts and data tools](Doc/Home/en-US.webp)

## Features

- **Remote commands.** Sign in with an in-game code or console token, run actions individually or in batches, and review server replies.
- **Characters and inventory.** Give characters, weapons and materials. Set levels, constellations and talents, customize artifact stats or try a community build.
- **Players and world.** Change player attributes, world level and unlocks. Spawn enemies and objects, teleport by coordinates or landmark, and adjust the weather and time.
- **Quests and achievements.** Find, accept and finish quests. Grant or revoke achievements in batches and adjust progress.
- **Server administration.** Create accounts, manage permissions and bans, and send mail with attachments to individual players or the entire server.
- **Automation.** Save custom commands, assign hotkeys and schedule actions with a repeat count and interval.
- **Data tools.** Browse localized game text and edit banners, shops, drops and events. Load the saved files on the server to apply changes.

## Screenshots

<table>
  <tr>
    <td width="50%" align="center"><a href="Doc/Home/Characters.webp"><img src="Doc/Home/Characters.webp" alt="Characters" width="100%"></a><br>Characters</td>
    <td width="50%" align="center"><a href="Doc/Home/Loadouts.webp"><img src="Doc/Home/Loadouts.webp" alt="Loadouts" width="100%"></a><br>Loadouts</td>
  </tr>
  <tr>
    <td width="50%" align="center"><a href="Doc/Home/Artifacts.webp"><img src="Doc/Home/Artifacts.webp" alt="Artifacts" width="100%"></a><br>Artifacts</td>
    <td width="50%" align="center"><a href="Doc/Home/Landmarks.webp"><img src="Doc/Home/Landmarks.webp" alt="Landmarks" width="100%"></a><br>Landmarks</td>
  </tr>
</table>

## Server support

| Server | Connection |
| --- | --- |
| Grasscutter | Connect through OpenCommand with an in-game code or a console token. |
| LunaGC / LunaGC-Renewed | Select **LunaGC / LunaGC-Renewed** and connect through OpenCommand. Available commands vary by fork. |
| AstaPS | Use OpenCommand 1.8.0. If detection is unavailable, select **AstaPS** and check the address (local default `http://127.0.0.1:8088`). |
| Open-Shen (experimental) | Requires a gRPC admin address, admin token and target UID. Supports a subset of actions. |

**Server folder**　GcTools checks its own folder first, then its immediate subfolders. If it finds several servers, choose one under **Settings → General → Server folder**. You can also drop the folder containing `config.json` or `open-shen.toml` there. Local setup, the text browser and the gacha, shop, drop and activity editors look for supported files automatically. Check changes in game after saving. Some AstaPS builds load banner and activity data from the JAR first.

**Server settings**　When GcTools detects a local server, you can install the plugin or connect from Home. You can also drop `config.json` or `open-shen.toml` into the folder field. For compatible `config.json` files, select **Server settings** next to the folder to edit stamina, energy, resin, welcome mail and console details. Changes affect all players. Restart the server after saving.

Overwriting a configuration, banner, shop, drop or activity file keeps one adjacent `.bak` copy. Restore it in the settings window or the modern editor’s **•••** menu. Keep backups private. After saving a supported table, **Reload now** is available on a matching local console connection. Grasscutter reloads configuration, language, banners, drops and shops together. AstaPS reloads only shops. Check the impact on all players before confirming.

**Hosting on this PC?** On the modern connection page, select **Connect to a local server**. Choose or drop your server folder if it wasn't detected. If changes are needed, stop the server before confirming. Start it again and connect once detected.

- For Grasscutter, LunaGC and AstaPS, GcTools can install the bundled [OpenCommand 1.8.0](https://github.com/jie65535/gc-opencommand-plugin/releases/tag/v1.8.0). It creates missing plugin settings with a random token, keeps existing settings and backs up the old plugin before an upgrade.
- For all-in-one Open-Shen, GcTools can back up the configuration and enable local administration. The new token grants full administrator access. Enter your in-game UID to connect. New game accounts need at least 3 characters for the username and 8 for the password.

Keep files containing tokens private. Manual connections are still available for remote servers and custom setups.

After connecting to Open-Shen, open **Gacha Editor** on the home page. Local setup tries to find the resource pack automatically. You can also choose a pack matching your region. Select a character or weapon banner, optionally change the featured items and end time, then select **Open now**. Use **Local schedule history** to update or close a banner. Changes affect the entire region. The server cannot list schedules, so check availability in the game.

In Teams, **Restore party** heals the party and refills energy where supported. Grasscutter spawns energy orbs. AstaPS offers a DPS test under More. It restores the party and starts a shared scene challenge. Read the result in game.

To repeat a fight, enable party recovery before spawning. Right-click **Spawn again** to assign the displayed setup to a shortcut. Switching accounts clears temporary records.

In the modern interface, **Travel** combines scenes and landmarks. Choose a landmark to teleport, adjust its coordinates or save a bookmark. The **Scenes**, **Dungeons** and **Cutscene** tabs show the full lists. A domain entrance takes you to the door. Select a domain under **Dungeons** to enter directly.

Press `Ctrl+V` in the landmark search box or any coordinate field to paste `1234 265 -981 3` or `/tp pos 1234 265 -981 3`. The final scene ID is optional. Pasting or single-clicking a recent destination shows a preview. Check the destination before teleporting. Right-click **Copy coordinates** to copy the teleport command.

Check quest progress before skipping one step. Read your position before leaving to set a return point for this login. Coordinates round to whole units. Save a named bookmark to keep it. With automatic AstaPS detection, preview a single supported inventory cleanup before confirming. Check in game before retrying an unconfirmed action.

## Quick start

Download the release `.exe` and run it on Windows with .NET Framework 4.8. To switch back to the original interface, select **Classic** in the lower left.

**Upgrading to [GcTools 2.2.0](https://github.com/jie65535/GrasscutterCommandGenerator/releases/tag/v2.2.0)**　In 2.1.0, select **Settings → General → Check for updates**. If you use a 2.2.0 preview, close the app and replace the old executable manually with `GcTools-v2.2.0.exe` from the stable release.

**Sign in with an in-game code**

1. Enter the game. Once your character can move, select **Connect to a server** in the upper right of Grasscutter Tools.
2. Select the server type, enter the OpenCommand address and select **Test address**. If you run the server on this PC, try the default address first.
3. Select **In-game code**, enter the UID shown at the bottom right of the game screen and select **Send code**. Enter the four digits you receive in the game to finish signing in.
4. Press **Ctrl + K**, search for “Sweet Flower” and prepare one item. Press **F5** if the action is waiting to run. If auto-run is enabled, check your inventory before sending anything again.

## FAQ

<details>
<summary>Why can I play but not connect with Grasscutter Tools?</summary>

The game and OpenCommand can use different addresses. Look for OpenCommand and its version in the test result. If you only see a player count, check that the server loaded the plugin or ask the host for the OpenCommand address and port.

</details>

<details>
<summary>Why do I get a permission error after signing in?</summary>

The code verifies your identity. The server determines which actions you can run. If you run the server yourself, follow **How to grant access** when it appears. Otherwise, ask the host to check your permissions.

</details>

## Development and contributions

<details>
<summary>Build and test on Windows</summary>

Use Visual Studio 2022 with the .NET Framework 4.8 developer pack. In a Developer Command Prompt, run these commands from the repository root.

```bat
msbuild Source/GrasscutterTools.sln /restore /t:Build /p:Configuration=Release
msbuild Source/Tests/ReleaseResources.proj
msbuild Source/Tests/Workbench.proj /p:Configuration=Release
```

To update game data, preview changes with [the resource tool](Tools/README.md) from the repository root. Add `--write` to apply them, then review [Resources](Source/GrasscutterTools/Resources) before rebuilding.

[Automated builds](https://github.com/jie65535/GrasscutterCommandGenerator/actions/workflows/build.yml)

</details>

[Report a bug or suggest a feature](https://github.com/jie65535/GrasscutterCommandGenerator/issues) or [submit a pull request](https://github.com/jie65535/GrasscutterCommandGenerator/pulls) for code and translation changes. Include the server type, plugin version and steps to reproduce a bug. Remove tokens, verification codes and private addresses from screenshots.

## Acknowledgements

Thanks to the developers, translators, testers and community members who share builds and game data.

[Grasscutter](https://github.com/Grasscutters/Grasscutter) · [LunaGC-Renewed](https://github.com/Merprose2/LunaGC-Renewed) · [Open-Shen](https://github.com/KingRainbow44/Open-Shen) · [OpenCommand](https://github.com/jie65535/gc-opencommand-plugin) · [CharacterBuilder](https://github.com/Penelopeep/CharacterBuilder) · [CharacterBuilderUpdate](https://github.com/kaedari1/CharacterBuilderUpdate) · [BetterGI](https://github.com/babalae/better-genshin-impact) · [genshin-db](https://github.com/theBowja/genshin-db) · [DeepSeek](https://www.deepseek.com/) · [OpenAI Codex (Astra)](https://openai.com/codex/)

## License

Grasscutter Tools is distributed under the [GNU Affero General Public License v3.0](LICENSE).
