# Starts Steam for this agent session. Sign-in stays a desktop step.
# After the game is installed and a login is remembered, start Steam in Offline Mode.
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot
. (Join-Path $PSScriptRoot 'steam-offline.ps1')
. (Join-Path $PSScriptRoot 'steam-client.ps1')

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

if (-not (Test-SteamClientReady)) {
    Write-Host 'Steam client files are missing. Finishing the client update before leaving Steam open.'
    Start-SteamClient
    Wait-SteamClientReady
}

# Start Steam from a detached tmux session so the client stays up after start exits.
$tmux = Get-Command tmux -ErrorAction SilentlyContinue
if ($tmux) {
    & tmux has-session -t steam 2>$null
    if ($LASTEXITCODE -ne 0) {
        & tmux new-session -d -s steam
        if ($LASTEXITCODE -ne 0) { throw 'Could not start the Steam tmux session.' }
    }
    & tmux send-keys -t steam "& '$steam'" Enter
    if ($LASTEXITCODE -ne 0) { throw 'Could not launch Steam from the tmux session.' }
} else {
    Start-SteamClient
}

$deadline = (Get-Date).AddSeconds(60)
while ((Get-Date) -lt $deadline) {
    if (Get-Process -Name 'steam' -ErrorAction SilentlyContinue) { break }
    Start-Sleep -Seconds 1
}
if (-not (Get-Process -Name 'steam' -ErrorAction SilentlyContinue)) {
    throw 'Steam did not stay running after start.'
}

if ($wantOffline) {
    Write-Host 'Started Steam. Offline Mode is requested when a remembered login is present.'
} else {
    Write-Host 'Started Steam. A person still has to sign in on the desktop.'
}
exit 0
