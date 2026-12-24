# Capture the Blackguards 2 window with PrintWindow, even if another window covers it.
# Example:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\capture-game.ps1 -OutFile game.png
param(
    [string]$OutFile = "game.png",
    [string]$WindowTitle = "Blackguards 2"
)

$ErrorActionPreference = 'Stop'
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class GameCap {
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@
Add-Type -AssemblyName System.Drawing

$script:hwnd = [IntPtr]::Zero
$cb = [GameCap+EnumProc]{
    param($h, $l)
    if (-not [GameCap]::IsWindowVisible($h)) { return $true }
    $sb = New-Object System.Text.StringBuilder 256
    [void][GameCap]::GetWindowText($h, $sb, 256)
    if ($sb.ToString() -eq $WindowTitle) { $script:hwnd = $h }
    return $true
}
[GameCap]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
if ($script:hwnd -eq [IntPtr]::Zero) { throw "game window not found: $WindowTitle" }

[GameCap]::ShowWindow($script:hwnd, 9) | Out-Null
[GameCap]::SetForegroundWindow($script:hwnd) | Out-Null
Start-Sleep -Milliseconds 200

$r = New-Object GameCap+RECT
[void][GameCap]::GetWindowRect($script:hwnd, [ref]$r)
$w = [Math]::Max(1, $r.Right - $r.Left)
$h = [Math]::Max(1, $r.Bottom - $r.Top)
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
[void][GameCap]::PrintWindow($script:hwnd, $hdc, 2)
$g.ReleaseHdc($hdc)
$bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()
Write-Output ("saved $OutFile hwnd=$($script:hwnd) ${w}x${h}")
