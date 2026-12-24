# SteamSetup.exe /S installs the bootstrapper only. The client files arrive when Steam.exe runs its first update.
$script:SteamExePath = 'C:\Program Files (x86)\Steam\steam.exe'
$script:SteamClientMarker = 'C:\Program Files (x86)\Steam\package\steam_client_win32.installed'

function Test-SteamClientReady {
    return (Test-Path $script:SteamClientMarker)
}

function Start-SteamClient {
    if (Get-Process -Name 'steam' -ErrorAction SilentlyContinue) { return }
    if (-not (Test-Path $script:SteamExePath)) {
        throw "Steam is not installed at $($script:SteamExePath)"
    }
    Start-Process -FilePath $script:SteamExePath | Out-Null
}

function Wait-SteamClientReady {
    param([int]$TimeoutSeconds = 900)

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-SteamClientReady) { return }
        if (-not (Get-Process -Name 'steam' -ErrorAction SilentlyContinue)) {
            Write-Host 'Steam exited before the client update finished. Starting it again.'
            Start-SteamClient
        }
        Start-Sleep -Seconds 2
    }
    throw 'Steam client update did not finish. package\steam_client_win32.installed is still missing.'
}

function Complete-SteamClientInstall {
    if (Test-SteamClientReady) {
        Write-Host 'Steam client files are already installed.'
        return
    }

    Write-Host 'Steam client files are not installed yet. Starting Steam to finish the client update. Sign-in stays outside this script.'
    Start-SteamClient
    Wait-SteamClientReady
    Start-Sleep -Seconds 5
    if (-not (Test-SteamClientReady)) {
        throw 'Steam client update reported ready, but the install marker is missing.'
    }

    . (Join-Path $PSScriptRoot 'steam-offline.ps1')
    Stop-SteamClient
    if (Test-Path 'C:\Program Files (x86)\Steam\config\loginusers.vdf') {
        throw 'Steam wrote a remembered login during the client update. The Build must not sign in.'
    }
    Write-Host 'Steam client update finished. Steam was closed without signing in.'
}
