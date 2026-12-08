# 完整功能測試（需系統管理員）：還原 → 套用 → 自動修復排程（模擬被 Windows 更新洗掉）
param([string]$Log = "$PSScriptRoot\..\test-result.log")
$ErrorActionPreference = 'Continue'
$exe = Resolve-Path "$PSScriptRoot\..\dist\XiangyuLab-Win11ClassicMenu.exe"
$a = [Reflection.Assembly]::LoadFile($exe)
$bf = [Reflection.BindingFlags]'Static,Public,NonPublic'
$MT = $a.GetType('XiangyuLab.ClassicMenu.MenuTweaks')
$FF = $a.GetType('XiangyuLab.ClassicMenu.FeatureFlags')
$pass = 0; $fail = 0
"===== 測試開始 $(Get-Date) =====" | Out-File $Log -Encoding utf8

function W($t) { $t | Out-File $Log -Append -Encoding utf8 }
function Status {
    $s = $MT.GetMethod('GetStatus', $bf).Invoke($null, @())
    W ("  OldKey={0} NewKey={1} IsClassic={2} AnyApplied={3} Auto={4}" -f $s.OldKey, $s.NewKey, $s.IsClassic, $s.AnyApplied, $s.AutoRepair)
    foreach ($f in $s.Features) { W ("  {0}: override={1} runtime={2}" -f $f.Id, $f.OverrideWritten, $f.RuntimeText) }
    return $s
}
function Check($name, $cond) {
    if ($cond) { W "  [通過] $name"; $script:pass++ } else { W "  [失敗] $name"; $script:fail++ }
}
$logCb = [Action[string]] { param($m) W "  > $m" }

try {
    W "`n--- 1. 還原成新版選單 ---"
    $MT.GetMethod('Restore', $bf).Invoke($null, @($logCb)) | Out-Null
    $MT.GetMethod('RestartExplorer', $bf).Invoke($null, @($logCb))
    $s = Status
    Check "兩個機碼已移除" (-not $s.OldKey -and -not $s.NewKey)
    Check "功能旗標覆寫已移除" (-not $s.AnyApplied)
    Check "執行階段交回 Windows 推送" ($s.Features[0].RuntimeText -notlike '*使用者設定*')

    W "`n--- 2. 再次改回舊版 ---"
    $MT.GetMethod('Apply', $bf).Invoke($null, @($logCb)) | Out-Null
    $MT.GetMethod('RestartExplorer', $bf).Invoke($null, @($logCb))
    $s = Status
    Check "已改回舊版" $s.IsClassic
    Check "執行階段為使用者停用" ($s.Features[0].RuntimeText -like '停用*使用者設定*')

    W "`n--- 3. 安裝登入時自動檢查 ---"
    $err = $MT.GetMethod('InstallAutoRepair', $bf).Invoke($null, @([string]$exe))
    W "  安裝結果：$(if ($err) { $err } else { '成功' })"
    Check "排程已建立" ($MT.GetMethod('IsAutoRepairInstalled', $bf).Invoke($null, @()))
    $installed = Join-Path ($MT.GetProperty('InstallDir', $bf).GetValue($null)) 'XiangyuLab-Win11ClassicMenu.exe'
    Check "程式已複製到 ProgramData" (Test-Path $installed)

    W "`n--- 4. 模擬 Windows 更新洗掉設定，執行排程 ---"
    Remove-Item 'HKCU:\Software\Classes\CLSID\{51668040-5e31-4023-bbe3-149163bd80f1}' -Recurse -Force
    $obf = $FF.GetMethod('ObfuscateId', $bf).Invoke($null, @([uint32]60813048))
    Remove-Item "HKLM:\SYSTEM\CurrentControlSet\Control\FeatureManagement\Overrides\8\$obf" -Recurse -Force
    $s = Status
    Check "模擬後判定為未完整套用" (-not $s.IsClassic)
    $sysLog = Join-Path ($MT.GetProperty('InstallDir', $bf).GetValue($null)) 'repair.log'
    $usrLog = Join-Path $env:LOCALAPPDATA 'XiangyuLab\Win11ClassicMenu\repair.log'
    Remove-Item $sysLog, $usrLog -ErrorAction SilentlyContinue

    # 4a. 系統部分：跟登入時一樣，由工作排程以最高權限執行
    schtasks.exe /Run /TN 'XiangyuLab\Win11ClassicMenuRepair' | Out-Null
    $deadline = (Get-Date).AddSeconds(40)
    while ((Get-Date) -lt $deadline -and -not (Test-Path $sysLog)) { Start-Sleep -Seconds 1 }
    Start-Sleep -Seconds 2
    $s = Status
    Check "系統部分（工作排程）補回功能旗標" $s.FlagsApplied

    # 4b. 使用者部分：跟登入時一樣，由一般權限啟動（模擬 HKCU Run）
    $runCmd = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').'XiangyuLab Win11ClassicMenu'
    W "  Run 機碼內容：$runCmd"
    runas.exe /trustlevel:0x20000 ($runCmd -replace '"', '') | Out-Null   # 路徑沒有空白，去掉引號避免 PowerShell 傳參數出錯
    $deadline = (Get-Date).AddSeconds(90)
    Start-Sleep -Seconds 2
    while ((Get-Date) -lt $deadline -and (Get-Process XiangyuLab-Win11ClassicMenu -ErrorAction SilentlyContinue)) { Start-Sleep -Seconds 1 }
    Start-Sleep -Seconds 1
    $s = Status
    Check "使用者部分（一般權限）補回機碼，完整修復" $s.IsClassic
    foreach ($l in $sysLog, $usrLog) {
        if (Test-Path $l) { W "  $l："; Get-Content $l -Encoding UTF8 | ForEach-Object { W "    $_" } }
    }

    W "`n--- 5. 移除自動檢查（回復原狀） ---"
    $err = $MT.GetMethod('RemoveAutoRepair', $bf).Invoke($null, @())
    W "  移除結果：$(if ($err) { $err } else { '成功' })"
    Check "排程已移除" (-not $MT.GetMethod('IsAutoRepairInstalled', $bf).Invoke($null, @()))
    Check "ProgramData 程式已刪除" (-not (Test-Path $installed))
    $s = Status
    Check "最終狀態仍為舊版" $s.IsClassic
}
catch { W "例外：$($_.Exception.InnerException.Message) $($_.Exception.Message)"; $fail++ }

W "`n===== 結果：通過 $pass 項，失敗 $fail 項 ====="
