<p align="center"><a href="README.md">English</a> · <strong>简体中文</strong> · <a href="README_zh-tw.md">繁體中文</a> · <a href="README_ru-RU.md">Русский</a></p>

<h1 align="center">
  <img src="Doc/Home/Banner.webp" alt="Grasscutter Tools" width="100%">
</h1>

<p align="center"><strong>一款为某动漫游戏设计的开源 GM 工具</strong></p>

<p align="center">
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/jie65535/GrasscutterCommandGenerator?style=flat-square"></a>
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/jie65535/GrasscutterCommandGenerator/total?style=flat-square"></a>
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/actions/workflows/build.yml"><img alt="Build" src="https://img.shields.io/github/actions/workflow/status/jie65535/GrasscutterCommandGenerator/build.yml?branch=main&amp;style=flat-square"></a>
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/github/license/jie65535/GrasscutterCommandGenerator?style=flat-square"></a>
  <img alt="Windows" src="https://img.shields.io/badge/platform-Windows-366ea6?style=flat-square">
</p>

<p align="center">
  <strong><a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases/latest">下载程序</a></strong> · <a href="https://gitee.com/jie65535/GrasscutterCommandGenerator/releases">Gitee 镜像</a> · <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases">更新日志</a> · <a href="https://github.com/jie65535/GrasscutterCommandGenerator/issues">问题反馈</a>
</p>

GcTools（Grasscutter Tools）是一款运行在 Windows 上的图形化 GM 工具。连接服务器后，选择角色、物品或地点即可执行操作，无需查阅命令参数。离线时也可以生成命令、编辑服务器配置文件。

![GcTools 首页，包含全局搜索、常用功能和数据工具](Doc/Home/zh-CN.webp)

## 功能特性

- **远程执行**　使用游戏内验证码或控制台令牌登录，直接执行操作、查看回复，也可以排队批量执行。
- **角色与物品**　获取角色、武器和材料，调整等级、命座和天赋，自定义圣遗物词条或使用社区配装。
- **账号与世界**　设置玩家属性、世界等级和开放状态，生成怪物与物件，按坐标或旅行地标传送，调整天气与时间。
- **任务与成就**　查找并接取、完成任务，批量授予或撤销成就，调整成就进度。
- **服务器管理**　创建账号、管理权限和封禁，向指定玩家或全服发送带附件的邮件。
- **常用命令与自动化**　保存自定义命令，设置快捷键，按时间间隔和次数运行定时任务。
- **数据工具**　浏览多语言游戏文本，编辑祈愿卡池、商店、掉落和活动配置。保存后需由服务器加载新文件。

## 界面预览

<table>
  <tr>
    <td width="50%" align="center"><a href="Doc/Home/Characters.webp"><img src="Doc/Home/Characters.webp" alt="角色管理" width="100%"></a><br>角色管理</td>
    <td width="50%" align="center"><a href="Doc/Home/Loadouts.webp"><img src="Doc/Home/Loadouts.webp" alt="角色配装" width="100%"></a><br>角色配装</td>
  </tr>
  <tr>
    <td width="50%" align="center"><a href="Doc/Home/Artifacts.webp"><img src="Doc/Home/Artifacts.webp" alt="圣遗物编辑" width="100%"></a><br>圣遗物编辑</td>
    <td width="50%" align="center"><a href="Doc/Home/Landmarks.webp"><img src="Doc/Home/Landmarks.webp" alt="旅行地标" width="100%"></a><br>旅行地标</td>
  </tr>
</table>

## 服务端支持

| 服务端 | 连接方式 |
| --- | --- |
| Grasscutter | 通过 OpenCommand 连接，使用游戏内验证码或控制台令牌登录 |
| LunaGC / LunaGC-Renewed | 同样使用 OpenCommand，选择「LunaGC / LunaGC-Renewed」。可用命令因分支而异 |
| AstaPS | 使用 OpenCommand 1.8.0。无法自动识别时手选「AstaPS」，本机默认地址为 `http://127.0.0.1:8088` |
| Open-Shen（实验性） | 使用 gRPC 管理地址、管理令牌和目标 UID，仅支持部分操作 |

**服务端目录**　GcTools 会先检查程序所在目录，再查找下一级子目录。找到多个服务端时，在「设置 → 常规 → 服务端目录」选一个，也可以直接拖入含 `config.json` 或 `open-shen.toml` 的目录。本地连接、奖池、商店、掉落、活动和文本浏览器会自动查找各自支持的文件。保存本地文件后请在游戏内核对效果，部分 AstaPS 版本会优先读取 JAR 内置的奖池和活动表。

**服务端设置**　新版首页发现本地服时可直接安装插件或连接。把 `config.json` 或 `open-shen.toml` 拖到服务端目录输入框也能识别。使用兼容的 `config.json` 时，点目录旁的「服务端设置」可调整体力、能量、树脂、欢迎邮件和控制台资料等。配置影响全服，保存后请重启服务端。

覆盖配置、奖池、商店、掉落或活动文件时，会在旁边保留一份 `.bak`。可在设置窗口或新版编辑器的「•••」里恢复。备份也可能含有敏感信息，请勿分享。通过本机控制台连接同一目录时，支持重载的表保存后可点「立即重载」。Grasscutter 会同时重载配置、语言、奖池、掉落和商店，AstaPS 仅重载商店。请先确认对全服的影响。

**本机开服**　打开新版「连接服务器」→「连接本地服务器」。如果没有自动识别，请选择或拖入服务端目录。需要写入时先停服，确认后再启动，等检测通过就能连接。

- Grasscutter、LunaGC 和 AstaPS 可直接安装内置的 [OpenCommand 1.8.0](https://github.com/jie65535/gc-opencommand-plugin/releases/tag/v1.8.0)。缺少插件配置时会一并创建并生成随机令牌。已有配置会保留，升级前会备份旧插件。
- Open-Shen 单机版可以备份配置并启用本机管理服务。新令牌拥有全部管理权限。连接时填游戏内 UID。新建游戏账号时，用户名至少 3 个字符，密码至少 8 个字符。

请勿分享含令牌的配置文件。远程服务器或自定义配置仍可手动连接。

连接 Open-Shen 后，打开首页的「奖池编辑器」。通过本机助手连接时，工具会尝试读取服务端资源包，也可以手动选择与区服一致的资源包。选中角色池或武器池，按需替换 UP、填写结束时间，点「立即开放」。从「本机排期记录」选择一条可调整或关闭，操作影响整个区服。服务端不提供排期列表，请在游戏内核对实际开放情况。

「队伍」页的「恢复战斗状态」会按服务端能力回血、补充能量。Grasscutter 会生成能量球。AstaPS 的更多操作中提供 DPS 测试，开始时会恢复队伍，挑战由同场玩家共享，结果在游戏内查看。

在「生成」页勾选「生成前恢复战斗状态」即可连续测试。右键「再次生成」可以把当前这组参数设为快捷键。切换账号后临时记录会清空。

新版界面的「旅行」合并了原来的场景和旅行地标。选择地标后可直接传送、调整坐标或存为书签。顶部的「场景」「秘境」「过场」分别列出完整数据。传送到「秘境入口」会抵达门口，从「秘境」标签页可直接进入。

在地标搜索框或任意坐标框按 `Ctrl+V`，可一次填入 `1234 265 -981 3` 或 `/tp pos 1234 265 -981 3`。最后一项是可选的场景 ID。粘贴或单击最近地点只会预览，核对后再传送。右键「复制坐标」可以复制传送命令。

任务详情可以查进度，AstaPS 跳步前会再次核对任务。出发前在「旅行」页读取当前位置，即可设置本次登录的返回点。坐标取整，长期保留请点「存为书签」。自动识别为 AstaPS 后，单条受支持的背包清理可先预览再确认。未收到明确回复时，请先在游戏内核对，避免重复执行。

## 快速开始

运行环境为 Windows 和 .NET Framework 4.8。下载发行版中的 `.exe` 文件，双击即可启动。默认使用新版界面，点左下角的「经典版」可切回原界面。

**升级到 [GcTools 2.2.0](https://github.com/jie65535/GrasscutterCommandGenerator/releases/tag/v2.2.0)**　2.1.0 用户可在「设置 → 常规」点击「检查更新」。已安装 2.2.0 预览版的用户请退出工具，下载正式版 `GcTools-v2.2.0.exe` 并手动替换旧程序。

**用游戏内验证码登录**

1. 进入游戏，等角色可以移动后，打开工具右上角的「连接服务器」。
2. 选择服务端类型，填写 OpenCommand 地址，点「检测地址」。如果服务器就在这台电脑上，可以先试默认地址。
3. 选择「游戏内验证码」，填入游戏右下角的 UID，点「发送验证码」。输入游戏里收到的四位数字，完成验证。
4. 按 **Ctrl + K** 搜索「甜甜花」，选择物品，数量填 1。准备好后按 **F5** 执行，再到游戏背包中确认。若已开启自动执行，无需重复操作。

## 常见问题

<details>
<summary>能进游戏，为什么工具连不上？</summary>

登录游戏和执行命令可能使用不同的地址。检测结果里应能看到 OpenCommand 和版本号。如果只显示在线人数，请确认服务器已加载插件，或向服主索取插件地址和端口。

</details>

<details>
<summary>已经通过验证码，为什么还提示权限不足？</summary>

验证码用于确认身份，能执行哪些操作由服务器决定。自己开服时，如果工具显示「查看授权方法」，按提示为当前 UID 授权。使用他人的服务器时，请联系服主确认权限。

</details>

## 开发与贡献

<details>
<summary>在 Windows 上构建和测试</summary>

安装 Visual Studio 2022 和 .NET Framework 4.8 开发包，打开开发人员命令提示符，在仓库根目录运行以下命令。

```bat
msbuild Source/GrasscutterTools.sln /restore /t:Build /p:Configuration=Release
msbuild Source/Tests/ReleaseResources.proj
msbuild Source/Tests/Workbench.proj /p:Configuration=Release
```

更新游戏数据时，在仓库根目录使用[资源工具](Tools/README.md)预览变更，加上 `--write` 写入。核对 [Resources](Source/GrasscutterTools/Resources) 后再重新构建。

[自动构建](https://github.com/jie65535/GrasscutterCommandGenerator/actions/workflows/build.yml)

</details>

欢迎通过 [Issues](https://github.com/jie65535/GrasscutterCommandGenerator/issues) 反馈问题或提出建议，也可以提交 [Pull Request](https://github.com/jie65535/GrasscutterCommandGenerator/pulls) 改进代码和翻译。反馈时请注明服务端类型、插件版本和复现步骤，截图请遮住令牌、验证码和私人地址。

交流 QQ 群　`835489603`

## 致谢

感谢所有参与开发、翻译、测试和分享游戏数据的社区成员。

[Grasscutter](https://github.com/Grasscutters/Grasscutter) · [LunaGC-Renewed](https://github.com/Merprose2/LunaGC-Renewed) · [Open-Shen](https://github.com/KingRainbow44/Open-Shen) · [OpenCommand](https://github.com/jie65535/gc-opencommand-plugin) · [CharacterBuilder](https://github.com/Penelopeep/CharacterBuilder) · [CharacterBuilderUpdate](https://github.com/kaedari1/CharacterBuilderUpdate) · [BetterGI](https://github.com/babalae/better-genshin-impact) · [genshin-db](https://github.com/theBowja/genshin-db) · [DeepSeek](https://www.deepseek.com/) · [OpenAI Codex (Astra)](https://openai.com/codex/)

## 开源协议

本项目采用 [GNU Affero General Public License v3.0](LICENSE)。
