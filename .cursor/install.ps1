# Builds and installs the mod toolkit when Blackguards 2 is already on the machine.
# A Build usually runs before anyone has signed in and downloaded the game, so a missing game is not a failure.
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot
. (Join-Path $PSScriptRoot 'steam-offline.ps1')

function Test-GameDir([string]$Path) {
    if (-not $Path) { return $false }
    return (Test-Path (Join-Path $Path 'Blackguards 2.exe'))
}

function Get-SteamRoots {
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($key in @(
        'HKCU:\Software\Valve\Steam',
        'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam',
        'HKLM:\SOFTWARE\Valve\Steam'
    )) {
        $item = Get-ItemProperty $key -ErrorAction SilentlyContinue
        if ($item -and $item.SteamPath) { [void]$roots.Add(($item.SteamPath -replace '/', '\')) }
        if ($item -and $item.InstallPath) { [void]$roots.Add(($item.InstallPath -replace '/', '\')) }
    }
    return $roots | Select-Object -Unique
}

function Get-SteamLibraries {
    $libraries = New-Object System.Collections.Generic.List[string]
    foreach ($steam in Get-SteamRoots) {
        if (-not $steam) { continue }
        [void]$libraries.Add($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (-not (Test-Path $vdf)) { continue }
        $text = [System.IO.File]::ReadAllText($vdf)
        foreach ($match in [regex]::Matches($text, '"path"\s+"([^"]+)"')) {
            [void]$libraries.Add(($match.Groups[1].Value -replace '\\\\', '\'))
        }
    }
    return $libraries | Select-Object -Unique
}

function Find-GameDir {
    $candidates = New-Object System.Collections.Generic.List[string]
    if ($env:BLACKGUARDS2_DIR) { [void]$candidates.Add($env:BLACKGUARDS2_DIR) }
    foreach ($library in Get-SteamLibraries) {
        [void]$candidates.Add((Join-Path $library 'steamapps\common\Blackguards 2'))
    }
    [void]$candidates.Add('C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2')
    [void]$candidates.Add('C:\Program Files\Steam\steamapps\common\Blackguards 2')

    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        if (Test-GameDir $candidate) { return (Resolve-Path $candidate).Path }
    }
    return $null
}

$game = Find-GameDir
if (-not $game) {
    Write-Host 'Blackguards 2 is not installed yet. Building the mod toolkit for later install.'
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $RepoRoot 'tools\build-release.ps1')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    exit 0
}

if (Get-Process -Name 'Blackguards 2' -ErrorAction SilentlyContinue) {
    throw 'Close Blackguards 2 before installing.'
}

Write-Host "Game folder: $game"
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $RepoRoot 'tools\build-release.ps1') -GameDir $game
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$installer = Join-Path $RepoRoot 'dist\Mablackguards-qol\scripts\install.ps1'
if (-not (Test-Path $installer)) { throw "Release installer was not built: $installer" }
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $installer -GameDir $game -SkipRuntimes
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$steamWasRunning = [bool](Get-Process -Name 'steam' -ErrorAction SilentlyContinue)
if ($steamWasRunning) { Stop-SteamClient }
[void](Set-SteamOfflineMode)
if ($steamWasRunning) {
    Start-Process -FilePath 'C:\Program Files (x86)\Steam\steam.exe'
    Write-Host 'Restarted Steam so Offline Mode can take effect.'
}
exit 0
