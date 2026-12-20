<p align="center"><a href="README.md">English</a> · <a href="README_zh-cn.md">简体中文</a> · <strong>繁體中文</strong> · <a href="README_ru-RU.md">Русский</a></p>

<h1 align="center">
  <img src="Doc/Home/Banner.webp" alt="Grasscutter Tools" width="100%">
</h1>

<p align="center"><strong>為某款動漫遊戲打造的開源 GM 工具</strong></p>

<p align="center">
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/jie65535/GrasscutterCommandGenerator?style=flat-square"></a>
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/jie65535/GrasscutterCommandGenerator/total?style=flat-square"></a>
  <a href="https://github.com/jie65535/GrasscutterCommandGenerator/actions/workflows/build.yml"><img alt="Build" src="https://img.shields.io/github/actions/workflow/status/jie65535/GrasscutterCommandGenerator/build.yml?branch=main&amp;style=flat-square"></a>
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/github/license/jie65535/GrasscutterCommandGenerator?style=flat-square"></a>
  <img alt="Windows" src="https://img.shields.io/badge/platform-Windows-366ea6?style=flat-square">
</p>

<p align="center">
  <strong><a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases/latest">下載程式</a></strong> · <a href="https://gitee.com/jie65535/GrasscutterCommandGenerator/releases">Gitee 鏡像</a> · <a href="https://github.com/jie65535/GrasscutterCommandGenerator/releases">更新記錄</a> · <a href="https://github.com/jie65535/GrasscutterCommandGenerator/issues">回報問題</a>
</p>

GcTools（Grasscutter Tools）是一款適用於 Windows 的圖形化 GM 工具。連線後，選擇角色、物品或地點即可執行操作，無須查閱指令參數。離線時也能產生指令、編輯伺服器設定檔。

![GcTools 首頁，包含全域搜尋、常用功能與資料工具](Doc/Home/zh-TW.webp)

## 快速開始

需要 Windows 和 .NET Framework 4.8。下載並執行發行版中的 `.exe` 檔案。

- **本機開服**　點選「連線至本機伺服器」，選取或拖入伺服器目錄。安裝外掛或修改設定前先停服，完成後重新啟動並連線。
- **遠端連線**　Grasscutter、LunaGC 和 AstaPS 使用 [OpenCommand](https://github.com/jie65535/gc-opencommand-plugin)。進入遊戲後，填入外掛位址和 UID，再輸入遊戲內收到的四位數驗證碼。
- **Open-Shen（實驗性）**　填入 gRPC 管理位址、管理權杖和目標 UID。僅支援部分操作，請妥善保管權杖。

按 **Ctrl + K** 搜尋物品、角色或功能。確認目標後，按 **F5** 執行待傳送的指令。

## 功能特色

- **角色與物品**　管理角色和配裝，發放武器、材料，編輯聖遺物。
- **世界與任務**　傳送、生成怪物、調整天氣，管理任務與成就。
- **伺服器管理**　管理帳號和權限、寄送郵件，編輯獎池、商店、掉落和活動。
- **指令工具**　預覽和批次執行指令，設定快速鍵與排程。

## 介面預覽

<table>
  <tr>
    <td width="50%" align="center"><a href="Doc/Home/Characters.webp"><img src="Doc/Home/Characters.webp" alt="角色管理" width="100%"></a><br>角色管理</td>
    <td width="50%" align="center"><a href="Doc/Home/Loadouts.webp"><img src="Doc/Home/Loadouts.webp" alt="角色配裝" width="100%"></a><br>角色配裝</td>
  </tr>
  <tr>
    <td width="50%" align="center"><a href="Doc/Home/Artifacts.webp"><img src="Doc/Home/Artifacts.webp" alt="聖遺物編輯" width="100%"></a><br>聖遺物編輯</td>
    <td width="50%" align="center"><a href="Doc/Home/Landmarks.webp"><img src="Doc/Home/Landmarks.webp" alt="旅行地標" width="100%"></a><br>旅行地標</td>
  </tr>
</table>

## 常見問題

<details>
<summary>能進入遊戲，為什麼工具無法連線？</summary>

登入遊戲和執行指令可能使用不同位址。檢測結果中應能看到 OpenCommand 和版本號。若只顯示線上人數，請確認伺服器已載入外掛，或向管理員詢問外掛位址和連接埠。

</details>

<details>
<summary>已通過驗證，為什麼還是顯示權限不足？</summary>

驗證碼用來確認身分，可執行的操作由伺服器決定。若是自己架設的伺服器，工具顯示「查看授權方法」時，可依照提示為目前的 UID 授權。使用他人的伺服器時，請聯絡管理員確認權限。

</details>

## 開發與貢獻

<details>
<summary>在 Windows 上建置與測試</summary>

安裝 Visual Studio 2022 與 .NET Framework 4.8 開發人員套件，開啟開發人員命令提示字元，在專案根目錄執行下列命令。

```bat
msbuild Source/GrasscutterTools.sln /restore /t:Build /p:Configuration=Release
msbuild Source/Tests/ReleaseResources.proj
msbuild Source/Tests/Workbench.proj /p:Configuration=Release
```

更新遊戲資料時，在儲存庫根目錄使用[資源工具](Tools/README.md)預覽變更，加上 `--write` 寫入。確認 [Resources](Source/GrasscutterTools/Resources) 後再重新建置。

[自動建置](https://github.com/jie65535/GrasscutterCommandGenerator/actions/workflows/build.yml)

</details>

歡迎透過 [Issues](https://github.com/jie65535/GrasscutterCommandGenerator/issues) 回報問題或提出建議，也可以提交 [Pull Request](https://github.com/jie65535/GrasscutterCommandGenerator/pulls) 改善程式碼與翻譯。回報時請附上伺服器類型、外掛版本與重現步驟，截圖請遮住權杖、驗證碼和私人位址。

## 致謝

感謝所有參與開發、翻譯、測試及分享遊戲資料的社群成員。

[Grasscutter](https://github.com/Grasscutters/Grasscutter) · [LunaGC-Renewed](https://github.com/Merprose2/LunaGC-Renewed) · [Open-Shen](https://github.com/KingRainbow44/Open-Shen) · [OpenCommand](https://github.com/jie65535/gc-opencommand-plugin) · [CharacterBuilder](https://github.com/Penelopeep/CharacterBuilder) · [CharacterBuilderUpdate](https://github.com/kaedari1/CharacterBuilderUpdate) · [BetterGI](https://github.com/babalae/better-genshin-impact) · [genshin-db](https://github.com/theBowja/genshin-db) · [DeepSeek](https://www.deepseek.com/) · [OpenAI Codex (Astra)](https://openai.com/codex/)

## 授權條款

本專案採用 [GNU Affero General Public License v3.0](LICENSE)。
