<p align="center">
  <img src="assets/icon_256.png" width="128" alt="圖示">
</p>

<h1 align="center">祥宇實驗室 Win11 經典右鍵選單還原工具</h1>

<p align="center">
  一鍵把 Windows 11 右鍵選單改回舊版（傳統）選單<br>
  <b>支援 21H2 ～ 26H2</b>，包含 2026 年 11 月更新後「舊方法失效」的新版選單
</p>

<p align="center">
  <a href="https://github.com/hhb01/XiangyuLab-Win11ClassicMenu/releases/latest/download/XiangyuLab-Win11ClassicMenu.exe"><b>⬇ 下載最新版 XiangyuLab-Win11ClassicMenu.exe</b></a>
  ・
  <a href="https://github.com/hhb01/XiangyuLab-Win11ClassicMenu/releases">所有版本</a>
</p>

---

## 為什麼需要這個工具？

過去網路上流傳的方法，是在登錄加入 `{86ca1aa0-…}` 這個機碼，就能讓 Win11 右鍵回到舊版選單。

但在 **2026 年 11 月之後的更新（KB5127936／KB5132061，26H2）**，微軟改用新的元件來顯示右鍵選單，並用「功能旗標」分批推送。**舊機碼從此失效**，重新啟動檔案總管也沒用。

本工具同時處理三件事，讓舊版右鍵選單回來：

| 項目 | 做法 | 適用版本 |
|---|---|---|
| 傳統舊版機碼 | `HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32` 設為空白 | 21H2 ～ 25H2 |
| 26H2 新版機碼 | `HKCU\Software\Classes\CLSID\{51668040-5e31-4023-bbe3-149163bd80f1}\InprocServer32` 設為空白 | 2026/11 更新後 |
| 功能旗標 | 以「使用者」優先權停用 `60813048`、`61934903`、`49453572` | 組建 26100 以上 |

## 截圖

| 改之前：Win11 新版右鍵選單 | 本工具 |
|---|---|
| <img src="docs/new-menu.png" width="300" alt="新版右鍵選單"> | <img src="docs/screenshot.png" width="420" alt="工具畫面"> |

## 使用方式

1. [下載 `XiangyuLab-Win11ClassicMenu.exe`](https://github.com/hhb01/XiangyuLab-Win11ClassicMenu/releases/latest/download/XiangyuLab-Win11ClassicMenu.exe)，按兩下執行，UAC 選「是」。
2. 按藍色的「**一鍵改回舊版右鍵選單**」。
3. **馬上生效**。在桌面按右鍵就是舊版選單。
4. 建議重新開機一次，讓功能旗標設定永久保存。

想改回新版：按「還原成新版選單」即可，會移除本工具寫入的所有設定。

> **SmartScreen 提示「Windows 已保護您的電腦」？**
> 因為程式沒有付費的程式碼簽章。請按「其他資訊 → 仍要執行」。程式碼完全公開在這個 repo，可以自行檢查或自己編譯。

### 功能
- 一鍵改回舊版／一鍵還原新版
- 即時顯示目前狀態：系統版本、兩個機碼、三個功能旗標（區分「微軟推送」或「使用者設定」）
- 單一執行檔約 250 KB，不用安裝，使用 Windows 內建的 .NET Framework 4.x
- **登入時自動檢查**：Windows 更新把選單改回新版時，登入後自動重新套用
- 指令列模式，方便批次部署

### 登入時自動檢查
勾選後，程式會複製到 `C:\ProgramData\XiangyuLab\Win11ClassicMenu\`，登入時分兩部分檢查：
- **系統部分**：一個以最高權限執行的工作排程 `XiangyuLab\Win11ClassicMenuRepair`，負責補回 HKLM 的功能旗標。
- **使用者部分**：`HKCU\...\Run` 的開機啟動項目，以一般權限補回兩個機碼並重新啟動檔案總管。

> 為什麼不全部放在工作排程？實測發現，從工作排程啟動的程式看到的 `HKCU\Software\Classes` 是另一份資料，寫入後檔案總管讀不到。

紀錄檔：`C:\ProgramData\XiangyuLab\Win11ClassicMenu\repair.log`（系統部分）、`%LOCALAPPDATA%\XiangyuLab\Win11ClassicMenu\repair.log`（使用者部分）。按「還原」時會一起移除排程與啟動項目。

### 指令列
```
XiangyuLab-Win11ClassicMenu.exe /apply           套用（不開視窗）
XiangyuLab-Win11ClassicMenu.exe /restore         還原
XiangyuLab-Win11ClassicMenu.exe /repair          （登入用）一般權限補回機碼
XiangyuLab-Win11ClassicMenu.exe /repair-system   （登入用）最高權限補回功能旗標
```
開啟視窗、`/apply`、`/restore` 會自動要求系統管理員權限。

## 原理：功能旗標是什麼？

Windows 用「功能旗標」（Feature Management）分批推出新功能：新程式碼早就裝在電腦裡，每個功能有一個編號，由微軟決定哪些電腦開啟。所以同樣是 26H2，有人已經是新版選單，有人還是舊版。

每個旗標的設定有「優先權」。新版右鍵選單是微軟以「服務」優先權（4）推送開啟的。本工具寫入優先權更高的「使用者」設定（8）把它關掉：
- **執行階段**：呼叫 `ntdll!RtlSetFeatureConfigurations`，立即生效。
- **開機設定**：寫入 `HKLM\SYSTEM\CurrentControlSet\Control\FeatureManagement\Overrides\8\<混淆後的編號>`，重新開機後由 Windows 載入，永久保存。

效果與 [ViVeTool](https://github.com/thebookisclosed/ViVe) 的 `/disable` 相同，但這是獨立實作（只參考公開的資料結構），不需要另外下載 ViVeTool。

## 注意事項
- 這不是微軟官方支援的方法，之後的 Windows 更新可能讓它失效。若失效，歡迎開 Issue 回報。
- 機碼寫在「目前使用者」底下。如果你用一般帳號、UAC 輸入的是**另一個**管理員帳號，機碼會寫到那個管理員帳號。請用要改選單的那個帳號（需具管理員權限）執行。
- 21H2～23H2 只會套用登錄機碼（與傳統方法相同）。作者的實測環境是 26H2。

## 自行編譯
只需要 Windows 內建的 .NET Framework 4.x，不用安裝 Visual Studio 或 SDK：
```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```
產出 `dist\XiangyuLab-Win11ClassicMenu.exe`。

| 路徑 | 說明 |
|---|---|
| `src/FeatureFlags.cs` | 功能旗標查詢／設定（ntdll 互通、登錄覆寫、編號混淆） |
| `src/MenuTweaks.cs` | 機碼、狀態判斷、套用／還原、自動檢查 |
| `src/MainForm.cs` | 圖形介面 |
| `src/Program.cs` | 進入點與指令列 |
| `tools/make-icon.ps1` | 把圖示原圖去背並轉成多尺寸 `.ico` |
| `tools/test-all.ps1` | 完整功能測試（以系統管理員執行，共 13 項） |

圖示原圖由 Codex 生成。

## 授權
[MIT License](LICENSE)

---
© 2026 祥宇實驗室 ・ [edu.hhb01.com](https://edu.hhb01.com)
