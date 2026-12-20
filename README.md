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

## Quick start

Download the release `.exe` and run it on Windows with .NET Framework 4.8.

- **Local server**　Select **Connect to a local server** and choose or drop the server folder. Stop the server before installing a plugin or changing its configuration. Restart it and connect.
- **Remote server**　Grasscutter, LunaGC and AstaPS use [OpenCommand](https://github.com/jie65535/gc-opencommand-plugin). Sign in to the game, enter the plugin address and your UID in GcTools, then enter the four-digit code sent in game.
- **Open-Shen (experimental)**　Enter the gRPC admin address, admin token and target UID. Only some actions are supported. Keep the token private.

Press **Ctrl + K** to find items, characters or actions. Check the target and press **F5** to run a pending command.

## Features

- **Characters and items**　Manage characters and loadouts, grant weapons and materials, and edit artifacts.
- **World and quests**　Teleport, spawn enemies, change the weather and manage quests and achievements.
- **Server management**　Manage accounts and permissions, send mail and edit banners, shops, drops and events.
- **Commands**　Preview and run batches, assign hotkeys and schedule tasks.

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
