# 編譯：使用 Windows 內建的 .NET Framework 4.x C# 編譯器，不需要安裝任何 SDK
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 `
    /out:"$out\XiangyuLab-Win11ClassicMenu.exe" `
    /win32icon:"$root\assets\app.ico" `
    /win32manifest:"$root\src\app.manifest" `
    /resource:"$root\assets\icon_256.png,logo.png" `
    /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    "$root\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw "編譯失敗" }
Get-Item "$out\XiangyuLab-Win11ClassicMenu.exe" | Select-Object Name, Length, LastWriteTime
