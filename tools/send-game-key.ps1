# Send a virtual-key press to the Blackguards 2 window. 13 is Enter, 27 is Escape.
# Example:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\send-game-key.ps1 -Vk 13
param(
    [Parameter(Mandatory = $true)]
    [int]$Vk,
    [string]$WindowTitle = "Blackguards 2"
)

$ErrorActionPreference = 'Stop'
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class GameKey {
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, int dwFlags, int dwExtraInfo);
}
"@

$script:hwnd = [IntPtr]::Zero
$cb = [GameKey+EnumProc]{
    param($h, $l)
    if (-not [GameKey]::IsWindowVisible($h)) { return $true }
    $sb = New-Object System.Text.StringBuilder 256
    [void][GameKey]::GetWindowText($h, $sb, 256)
    if ($sb.ToString() -eq $WindowTitle) { $script:hwnd = $h }
    return $true
}
[GameKey]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
if ($script:hwnd -eq [IntPtr]::Zero) { throw "game window not found: $WindowTitle" }

[GameKey]::ShowWindow($script:hwnd, 9) | Out-Null
[GameKey]::SetForegroundWindow($script:hwnd) | Out-Null
Start-Sleep -Milliseconds 250
[GameKey]::keybd_event([byte]$Vk, 0, 0, 0)
Start-Sleep -Milliseconds 60
[GameKey]::keybd_event([byte]$Vk, 0, 2, 0)
Write-Output ("sent vk=$Vk")
