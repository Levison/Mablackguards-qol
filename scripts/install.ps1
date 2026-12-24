# Installs BepInEx, the Unity 4 patch, required runtimes, and the QoL plugins into Blackguards 2.
param(
    [Parameter(Position = 0)]
    [string]$GameDir = "",
    [switch]$SkipRuntimes
)

$ErrorActionPreference = 'Stop'
$PackageRoot = Split-Path -Parent $PSScriptRoot
$Payload = Join-Path $PackageRoot 'payload'
$BepInExUrl = 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x86_5.4.23.6.zip'
$BepInExSha = 'A4024DAFACA5D3784097E34B3C2921415030C0B461E52F30053ED8914BE9622D'
$DirectXUrl = 'https://download.microsoft.com/download/8/4/A/84A35BF1-DAFE-4AE8-82AF-AD2AE20B6B14/directx_Jun2010_redist.exe'
$Vc2010Url = 'https://download.microsoft.com/download/1/6/5/165255E7-1014-4D0A-B094-B6A430A6BFFC/vcredist_x86.exe'
$Vc2013Url = 'https://download.microsoft.com/download/2/E/6/2E61CFA4-993B-4DD4-91DA-3737CD5CD6E3/vcredist_x86.exe'

function Write-Step([string]$Message) {
    Write-Host ""
    Write-Host $Message
}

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

function Find-GameDir([string]$Requested) {
    if (Test-GameDir $Requested) { return (Resolve-Path $Requested).Path }
    if ($Requested) { throw "Blackguards 2.exe was not found in: $Requested" }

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
    throw 'Could not find Blackguards 2. Pass the game folder as the first argument.'
}

function Test-IsAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-CanWrite([string]$Path) {
    $probe = Join-Path $Path ('.mablackguards-write-' + [guid]::NewGuid().ToString('N'))
    try {
        [System.IO.File]::WriteAllText($probe, 'ok')
        Remove-Item $probe -Force
        return $true
    } catch {
        return $false
    }
}

function Invoke-Download([string]$Url, [string]$OutFile) {
    Write-Host "Downloading $Url"
    & curl.exe -L --fail --retry 3 --retry-delay 2 -o $OutFile $Url
    if ($LASTEXITCODE -ne 0) { throw "Download failed: $Url" }
}

function Get-MissingRuntimeNames {
    $missing = @()
    $wow = Join-Path $env:WINDIR 'SysWOW64'
    foreach ($name in @('d3dx9_43.dll', 'xinput1_3.dll', 'XAudio2_7.dll', 'X3DAudio1_7.dll')) {
        if (-not (Test-Path (Join-Path $wow $name))) { $missing += $name }
    }
    if (-not (Test-Path (Join-Path $wow 'msvcr100.dll'))) { $missing += 'Visual C++ 2010 x86' }
    if (-not (Test-Path (Join-Path $wow 'msvcr120.dll'))) { $missing += 'Visual C++ 2013 x86' }
    return $missing
}

function Install-Runtimes([string]$WorkDir) {
    $missing = @(Get-MissingRuntimeNames)
    if ($missing.Count -eq 0) {
        Write-Host 'Required 32-bit runtimes are already present.'
        return
    }

    Write-Host ('Missing runtimes: ' + ($missing -join ', '))
    if (-not (Test-IsAdmin)) {
        throw 'Installing the missing runtimes needs an elevated prompt. Right-click the installer and choose Run as administrator.'
    }

    $needDirectX = $false
    foreach ($name in @('d3dx9_43.dll', 'xinput1_3.dll', 'XAudio2_7.dll', 'X3DAudio1_7.dll')) {
        if ($missing -contains $name) { $needDirectX = $true }
    }

    if ($needDirectX) {
        $dxExe = Join-Path $WorkDir 'directx_Jun2010_redist.exe'
        $dxDir = Join-Path $WorkDir 'dxredist'
        Invoke-Download $DirectXUrl $dxExe
        if (Test-Path $dxDir) { Remove-Item $dxDir -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $dxDir | Out-Null
        $extract = Start-Process -FilePath $dxExe -ArgumentList @('/Q', "/T:$dxDir") -Wait -PassThru
        if ($extract.ExitCode -ne 0) { throw "DirectX extract failed with exit code $($extract.ExitCode)" }
        $setup = Join-Path $dxDir 'DXSETUP.exe'
        if (-not (Test-Path $setup)) { throw 'DXSETUP.exe was not extracted.' }
        $install = Start-Process -FilePath $setup -ArgumentList '/silent' -Wait -PassThru
        if ($install.ExitCode -ne 0) { throw "DirectX setup failed with exit code $($install.ExitCode)" }
    }

    if ($missing -contains 'Visual C++ 2010 x86') {
        $vc = Join-Path $WorkDir 'vcredist2010_x86.exe'
        Invoke-Download $Vc2010Url $vc
        $install = Start-Process -FilePath $vc -ArgumentList @('/q', '/norestart') -Wait -PassThru
        if ($install.ExitCode -ne 0 -and $install.ExitCode -ne 3010) {
            throw "Visual C++ 2010 install failed with exit code $($install.ExitCode)"
        }
    }

    if ($missing -contains 'Visual C++ 2013 x86') {
        $vc = Join-Path $WorkDir 'vcredist2013_x86.exe'
        Invoke-Download $Vc2013Url $vc
        $install = Start-Process -FilePath $vc -ArgumentList @('/install', '/quiet', '/norestart') -Wait -PassThru
        if ($install.ExitCode -ne 0 -and $install.ExitCode -ne 3010) {
            throw "Visual C++ 2013 install failed with exit code $($install.ExitCode)"
        }
    }

    $stillMissing = @(Get-MissingRuntimeNames)
    if ($stillMissing.Count -gt 0) {
        throw ('Runtime install finished, but these are still missing: ' + ($stillMissing -join ', '))
    }
    Write-Host 'Required 32-bit runtimes are installed.'
}

function Set-IniKey([string]$Path, [string]$Section, [string]$Key, [string]$Value) {
    $utf8 = New-Object System.Text.UTF8Encoding $false
    $lines = @()
    if (Test-Path $Path) {
        $lines = [System.IO.File]::ReadAllLines($Path)
    }

    $sectionHeader = '[' + $Section + ']'
    $sectionIndex = -1
    $nextSection = $lines.Count
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i].Trim() -eq $sectionHeader) {
            $sectionIndex = $i
            for ($j = $i + 1; $j -lt $lines.Count; $j++) {
                if ($lines[$j].Trim().StartsWith('[') -and $lines[$j].Trim().EndsWith(']')) {
                    $nextSection = $j
                    break
                }
            }
            break
        }
    }

    $newLine = $Key + ' = ' + $Value
    if ($sectionIndex -lt 0) {
        $updated = New-Object System.Collections.Generic.List[string]
        foreach ($line in $lines) { [void]$updated.Add($line) }
        if ($updated.Count -gt 0 -and $updated[$updated.Count - 1] -ne '') { [void]$updated.Add('') }
        [void]$updated.Add($sectionHeader)
        [void]$updated.Add('')
        [void]$updated.Add($newLine)
        [System.IO.File]::WriteAllLines($Path, $updated.ToArray(), $utf8)
        return
    }

    for ($i = $sectionIndex + 1; $i -lt $nextSection; $i++) {
        if ($lines[$i] -match ('^\s*' + [regex]::Escape($Key) + '\s*=')) {
            $lines[$i] = $newLine
            [System.IO.File]::WriteAllLines($Path, $lines, $utf8)
            return
        }
    }

    $updated = New-Object System.Collections.Generic.List[string]
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($i -eq $nextSection) { [void]$updated.Add($newLine) }
        [void]$updated.Add($lines[$i])
    }
    if ($nextSection -eq $lines.Count) { [void]$updated.Add($newLine) }
    [System.IO.File]::WriteAllLines($Path, $updated.ToArray(), $utf8)
}

try {
    Write-Host 'Mablackguards QoL installer'
    $game = Find-GameDir $GameDir
    Write-Host "Game folder: $game"

    if (Get-Process -Name 'Blackguards 2' -ErrorAction SilentlyContinue) {
        throw 'Close Blackguards 2 before installing.'
    }

    if (-not (Test-CanWrite $game)) {
        throw "Cannot write to $game. Run the installer as administrator."
    }

    $work = Join-Path $env:TEMP ('Mablackguards-qol-setup-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $work | Out-Null

    Write-Step 'Checking runtimes'
    if ($SkipRuntimes) {
        Write-Host 'Runtime install skipped.'
    } else {
        Install-Runtimes $work
    }

    Write-Step 'Installing BepInEx 5.4.23.6 x86'
    $bepZip = Join-Path $work 'BepInEx_win_x86_5.4.23.6.zip'
    Invoke-Download $BepInExUrl $bepZip
    $actual = (Get-FileHash $bepZip -Algorithm SHA256).Hash
    if ($actual -ne $BepInExSha) {
        throw "BepInEx SHA256 mismatch. Expected $BepInExSha, got $actual"
    }
    & tar.exe -xf $bepZip -C $game
    if ($LASTEXITCODE -ne 0) { throw 'Could not extract BepInEx into the game folder.' }

    $coreDll = Join-Path $game 'BepInEx\core\BepInEx.dll'
    $originalDll = Join-Path $game 'BepInEx\core\BepInEx.dll.original'
    if (-not (Test-Path $coreDll)) { throw "BepInEx.dll was not installed: $coreDll" }
    if (-not (Test-Path $originalDll)) {
        Copy-Item $coreDll $originalDll
        Write-Host "Saved unpatched loader as $originalDll"
    } else {
        Copy-Item $originalDll $coreDll -Force
        Write-Host 'Restored the unpatched loader before applying the Unity 4 patch.'
    }

    Write-Step 'Patching BepInEx for Unity 4'
    $patcher = Join-Path $Payload 'tools\PatchBepInExThreading.exe'
    $cecil = Join-Path $Payload 'tools\Mono.Cecil.dll'
    if (-not (Test-Path $patcher)) { throw "Patcher missing from the release package: $patcher" }
    if (-not (Test-Path $cecil)) { throw "Mono.Cecil.dll missing from the release package: $cecil" }
    & $patcher $coreDll
    if ($LASTEXITCODE -ne 0) { throw "BepInEx patch failed with exit code $LASTEXITCODE" }

    Write-Step 'Setting the Unity 4 chainloader entry point'
    $configDir = Join-Path $game 'BepInEx\config'
    New-Item -ItemType Directory -Force -Path $configDir | Out-Null
    $config = Join-Path $configDir 'BepInEx.cfg'
    Set-IniKey $config 'Preloader.Entrypoint' 'Type' 'MonoBehaviour'
    Write-Host "Set [Preloader.Entrypoint] Type = MonoBehaviour in $config"

    Write-Step 'Copying plugins'
    $pluginSource = Join-Path $Payload 'plugins'
    $pluginDest = Join-Path $game 'BepInEx\plugins'
    New-Item -ItemType Directory -Force -Path $pluginDest | Out-Null
    $plugins = @(Get-ChildItem $pluginSource -Filter '*.dll' -File -ErrorAction SilentlyContinue)
    if ($plugins.Count -eq 0) { throw "No plugin DLLs found in $pluginSource" }
    foreach ($plugin in $plugins) {
        Copy-Item $plugin.FullName (Join-Path $pluginDest $plugin.Name) -Force
        Write-Host ("Copied " + $plugin.Name)
    }

    Write-Host ""
    Write-Host 'Install complete.'
    Write-Host 'Set Steam to Offline Mode, then launch Blackguards 2 through Steam. Press F8 to cycle battle speed. Options > Game toggles combat walk speed.'
    exit 0
} catch {
    Write-Host ""
    Write-Host ('ERROR: ' + $_.Exception.Message)
    exit 1
}
