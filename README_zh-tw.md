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

## 功能特色

- **遠端執行**　使用遊戲內驗證碼或主控台權杖登入，直接執行操作並查看回覆，也可以加入佇列批次執行。
- **角色與物品**　取得角色、武器和素材，調整等級、命之座和天賦，自訂聖遺物詞條或使用社群配裝。
- **帳號與世界**　設定玩家屬性、世界等級和開放狀態，生成怪物與物件，依座標或旅行地標傳送，調整天氣與時間。
- **任務與成就**　搜尋、接取及完成任務，批次授予或撤銷成就，調整成就進度。
- **伺服器管理**　建立帳號、管理權限與封鎖名單，寄送附有物品的郵件給指定玩家或全服玩家。
- **常用指令與自動化**　儲存自訂指令、設定快捷鍵，依時間間隔和次數執行排程工作。
- **資料工具**　瀏覽多語言遊戲文字，編輯祈願卡池、商店、掉落物與活動設定。儲存後需由伺服器載入新檔案。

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

## 伺服器支援

| 伺服器 | 連線方式 |
| --- | --- |
| Grasscutter | 透過 OpenCommand 連線，使用遊戲內驗證碼或主控台權杖登入 |
| LunaGC / LunaGC-Renewed | 同樣使用 OpenCommand，請選擇「LunaGC / LunaGC-Renewed」。可用指令依分支而異 |
| AstaPS | 使用 OpenCommand 1.8.0。無法自動辨識時手動選擇「AstaPS」，本機預設位址為 `http://127.0.0.1:8088` |
| Open-Shen（實驗性） | 使用 gRPC 管理位址、管理權杖及目標 UID，目前僅支援部分操作 |

**伺服器目錄**　GcTools 會先檢查程式所在目錄，再搜尋下一層子目錄。找到多個伺服器時，在「設定 → 一般 → 伺服器目錄」選取一個，也可以直接拖入含 `config.json` 或 `open-shen.toml` 的目錄。本機連線、獎池、商店、掉落、活動和文字瀏覽器會自動尋找各自支援的檔案。儲存本機檔案後請在遊戲內確認效果，部分 AstaPS 版本會優先讀取 JAR 內建的獎池和活動表。

**伺服器設定**　新版首頁偵測到本機伺服器時可直接安裝外掛或連線。將 `config.json` 或 `open-shen.toml` 拖至伺服器目錄輸入框也能辨識。使用相容的 `config.json` 時，點目錄旁的「伺服器設定」可調整體力、能量、樹脂、歡迎郵件和主控台資料等。設定影響所有玩家，儲存後請重新啟動伺服器。

覆寫設定、獎池、商店、掉落或活動檔案時，會在旁邊保留一份 `.bak`。可在設定視窗或新版編輯器的「•••」中還原。備份也可能包含敏感資訊，請勿分享。透過本機主控台連線至相同目錄時，儲存支援的資料表後可點「立即重新載入」。Grasscutter 會同時重新載入設定、語言、獎池、掉落和商店，AstaPS 僅重新載入商店。請先確認對所有玩家的影響。

**本機開服**　開啟新版的「連線至本機伺服器」。若未自動偵測到，請選取或拖入伺服器目錄。需要寫入時先停服，確認後再啟動，等檢測通過就能連線。

- Grasscutter、LunaGC 和 AstaPS 可直接安裝內建的 [OpenCommand 1.8.0](https://github.com/jie65535/gc-opencommand-plugin/releases/tag/v1.8.0)。缺少外掛設定時會一併建立並產生隨機權杖。已有設定會保留，升級前會備份舊外掛。
- Open-Shen 單機版可備份設定並啟用本機管理服務。新權杖擁有全部管理權限。連線時填入遊戲內 UID。建立遊戲帳號時，使用者名稱至少 3 個字元，密碼至少 8 個字元。

請勿分享含權杖的設定檔。遠端伺服器或自訂設定仍可手動連線。

連線至 Open-Shen 後，開啟首頁的「獎池編輯器」。透過本機助手連線時，工具會嘗試讀取伺服器資源包，也可手動選擇與區服相符的資源包。選取角色池或武器池，視需要替換 UP、填寫結束時間，點「立即開放」。從「本機排程記錄」選取一筆即可調整或關閉，操作影響整個區服。伺服器不提供排程清單，請在遊戲內核對實際開放情況。

「隊伍」頁的「恢復戰鬥狀態」會依伺服器支援的功能回血、補充能量。Grasscutter 會生成能量球。AstaPS 的更多操作中提供 DPS 測試，開始時會恢復隊伍，挑戰由同場玩家共用，結果在遊戲內查看。

在「生成」頁勾選「生成前恢復戰鬥狀態」即可連續測試。右鍵點選「再次生成」可將這組參數設為快速鍵。切換帳號後會清除暫存紀錄。

新版介面的「旅行」整合了原本的場景和旅行地標。選取地標後可直接傳送、調整座標或存為書籤。頂端的「場景」「祕境」「過場」分別列出完整資料。傳送到「秘境入口」會抵達門口，從「祕境」分頁可直接進入。

在地標搜尋欄或任一座標欄按 `Ctrl+V`，可一次填入 `1234 265 -981 3` 或 `/tp pos 1234 265 -981 3`。最後一項是可省略的場景 ID。貼上或點一下最近地點只會顯示預覽，核對後再傳送。右鍵點選「複製座標」可複製傳送指令。

任務詳情可以查進度，AstaPS 跳步前會再次核對任務。出發前在「旅行」頁讀取目前位置，即可設定本次登入的返回點。座標取整，長期保留請點「存為書籤」。自動辨識為 AstaPS 後，單條受支援的背包清理可先預覽再確認。未收到明確回覆時，請先在遊戲內核對，避免重複執行。

## 快速開始

執行環境為 Windows 和 .NET Framework 4.8。下載發行版中的 `.exe` 檔案，按兩下即可啟動。預設使用新版介面，點選左下角的「經典版」可切回原本的介面。

**升級至 [GcTools 2.2.0](https://github.com/jie65535/GrasscutterCommandGenerator/releases/tag/v2.2.0)**　2.1.0 使用者可在「設定 → 一般」點選「檢查更新」。已安裝 2.2.0 預覽版的使用者請關閉工具，下載正式版 `GcTools-v2.2.0.exe` 並手動替換舊程式。

**使用遊戲內驗證碼登入**

1. 進入遊戲，等角色可以移動後，點選工具右上角的「連線伺服器」。
2. 選擇伺服器類型，填入 OpenCommand 位址，點選「檢測位址」。若伺服器就在這台電腦上，可先試用預設位址。
3. 選擇「遊戲內驗證碼」，填入遊戲右下角的 UID，點選「傳送驗證碼」。輸入遊戲裡收到的四位數字，完成驗證。
4. 按 **Ctrl + K** 搜尋「甜甜花」，選取物品，將數量設為 1。準備好後按 **F5** 執行，再到遊戲背包中確認。若已開啟自動執行，無須重複操作。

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
