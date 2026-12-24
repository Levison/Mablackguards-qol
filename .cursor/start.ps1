# Starts Steam for this agent session. Sign-in stays a desktop step.
# After the game is installed, start Steam in Offline Mode.
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

$steam = 'C:\Program Files (x86)\Steam\steam.exe'
if (-not (Test-Path $steam)) {
    Write-Host "Steam is not installed at $steam"
    exit 0
}

$running = Get-Process -Name 'steam' -ErrorAction SilentlyContinue
if ($running) {
    Write-Host 'Steam is already running.'
    exit 0
}

$gameExe = 'C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2\Blackguards 2.exe'
if (Test-Path $gameExe) {
    Start-Process -FilePath $steam -ArgumentList @('-offline')
    Write-Host 'Started Steam in Offline Mode because Blackguards 2 is installed.'
} else {
    Start-Process -FilePath $steam
    Write-Host 'Started Steam. A person still has to sign in on the desktop.'
}
exit 0
