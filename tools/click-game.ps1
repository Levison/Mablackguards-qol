# Click a screen coordinate after focusing the Blackguards 2 window.
# Coordinates are desktop pixels. Example:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\click-game.ps1 -X 512 -Y 430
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
public class GameMouse {
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
  [DllImport("user32.dll")] public static extern void mouse_event(int dwFlags, int dx, int dy, int dwData, int dwExtraInfo);
}
"@

$script:hwnd = [IntPtr]::Zero
$cb = [GameMouse+EnumProc]{
    param($h, $l)
    if (-not [GameMouse]::IsWindowVisible($h)) { return $true }
    $sb = New-Object System.Text.StringBuilder 256
    [void][GameMouse]::GetWindowText($h, $sb, 256)
    if ($sb.ToString() -eq $WindowTitle) { $script:hwnd = $h }
    return $true
}
[GameMouse]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
if ($script:hwnd -eq [IntPtr]::Zero) { throw "game window not found: $WindowTitle" }

[GameMouse]::ShowWindow($script:hwnd, 9) | Out-Null
[GameMouse]::SetForegroundWindow($script:hwnd) | Out-Null
Start-Sleep -Milliseconds 300
[GameMouse]::SetCursorPos($X, $Y) | Out-Null
Start-Sleep -Milliseconds 150
[GameMouse]::mouse_event(0x0002, 0, 0, 0, 0)
Start-Sleep -Milliseconds 80
[GameMouse]::mouse_event(0x0004, 0, 0, 0, 0)
Write-Output "mouse_event click $X,$Y"
