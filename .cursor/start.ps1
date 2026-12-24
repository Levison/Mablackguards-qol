# Starts Steam for this agent session. Sign-in stays a desktop step.
# After the game is installed and a login is remembered, start Steam in Offline Mode.
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot
. (Join-Path $PSScriptRoot 'steam-offline.ps1')

$steam = 'C:\Program Files (x86)\Steam\steam.exe'
if (-not (Test-Path $steam)) {
    Write-Host "Steam is not installed at $steam"
    exit 0
}

$gameExe = 'C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\Blackguards 2.exe'
$wantOffline = Test-Path $gameExe

$running = Get-Process -Name 'steam' -ErrorAction SilentlyContinue
if ($running) {
    Write-Host 'Steam is already running.'
    exit 0
}

if ($wantOffline) {
    [void](Set-SteamOfflineMode)
}

Start-Process -FilePath $steam
if ($wantOffline) {
    Write-Host 'Started Steam. Offline Mode is requested when a remembered login is present.'
} else {
    Write-Host 'Started Steam. A person still has to sign in on the desktop.'
}
exit 0
