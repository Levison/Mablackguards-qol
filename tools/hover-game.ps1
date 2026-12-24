# Move the cursor over a screen coordinate after focusing the Blackguards 2 window.
# Example:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\hover-game.ps1 -X 320 -Y 445
param(
    [Parameter(Mandatory = $true)]
    [int]$X,
    [Parameter(Mandatory = $true)]
    [int]$Y,
    [string]$WindowTitle = "Blackguards 2"
)

$ErrorActionPreference = 'Stop'
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class GameHover {
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
}
"@

$script:hwnd = [IntPtr]::Zero
$cb = [GameHover+EnumProc]{
    param($h, $l)
    if (-not [GameHover]::IsWindowVisible($h)) { return $true }
    $sb = New-Object System.Text.StringBuilder 256
    [void][GameHover]::GetWindowText($h, $sb, 256)
    if ($sb.ToString() -eq $WindowTitle) { $script:hwnd = $h }
    return $true
}
[GameHover]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
if ($script:hwnd -eq [IntPtr]::Zero) { throw "game window not found: $WindowTitle" }

[GameHover]::ShowWindow($script:hwnd, 9) | Out-Null
[GameHover]::SetForegroundWindow($script:hwnd) | Out-Null
Start-Sleep -Milliseconds 250
[GameHover]::SetCursorPos($X, $Y) | Out-Null
Write-Output "hover $X,$Y"
