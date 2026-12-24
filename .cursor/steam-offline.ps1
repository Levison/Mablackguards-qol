# Sets a remembered Steam login to start in Offline Mode.
# Steam rewrites loginusers.vdf when it exits, so call this only while Steam is stopped.
function Set-SteamOfflineMode {
    $login = 'C:\Program Files (x86)\Steam\config\loginusers.vdf'
    if (-not (Test-Path $login)) {
        Write-Host 'Steam has no remembered login. Offline Mode stays unset until someone signs in.'
        return $false
    }

    $text = [System.IO.File]::ReadAllText($login)
    if ($text -notmatch '"RememberPassword"\s+"1"') {
        Write-Host 'Steam has no remembered password. Offline Mode stays unset.'
        return $false
    }

    $updated = [regex]::Replace($text, '"WantsOfflineMode"\s+"[^"]*"', '"WantsOfflineMode"		"1"')
    if ($updated -notmatch '"WantsOfflineMode"') {
        throw 'Steam loginusers.vdf has no WantsOfflineMode entry.'
    }
    if ($updated -match '"SkipOfflineModeWarning"') {
        $updated = [regex]::Replace($updated, '"SkipOfflineModeWarning"\s+"[^"]*"', '"SkipOfflineModeWarning"		"1"')
    }

    if ($updated -eq $text) {
        Write-Host 'Steam is already set to start in Offline Mode.'
        return $true
    }

    $utf8 = New-Object System.Text.UTF8Encoding $false
    [System.IO.File]::WriteAllText($login, $updated, $utf8)
    Write-Host 'Set Steam to start in Offline Mode.'
    return $true
}

function Stop-SteamClient {
    $steam = 'C:\Program Files (x86)\Steam\steam.exe'
    if (-not (Get-Process -Name 'steam','steamwebhelper' -ErrorAction SilentlyContinue)) { return }
    if (-not (Test-Path $steam)) { return }

    Start-Process -FilePath $steam -ArgumentList @('-shutdown') | Out-Null
    $deadline = (Get-Date).AddSeconds(90)
    while ((Get-Date) -lt $deadline) {
        if (-not (Get-Process -Name 'steam','steamwebhelper' -ErrorAction SilentlyContinue)) { return }
        Start-Sleep -Seconds 1
    }

    Start-Process -FilePath $steam -ArgumentList @('-shutdown') | Out-Null
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline) {
        if (-not (Get-Process -Name 'steam','steamwebhelper' -ErrorAction SilentlyContinue)) { return }
        Start-Sleep -Seconds 1
    }

    Get-Process -Name 'steam','steamwebhelper' -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 2
    if (Get-Process -Name 'steam','steamwebhelper' -ErrorAction SilentlyContinue) {
        throw 'Steam did not exit after -shutdown.'
    }
}
