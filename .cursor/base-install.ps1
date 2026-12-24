# Prepares the Windows cloud machine: 32-bit game runtimes and the Steam client.
# Does not sign in to Steam and does not download Blackguards 2.
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

$DirectXUrl = 'https://download.microsoft.com/download/8/4/A/84A35BF1-DAFE-4AE8-82AF-AD2AE20B6B14/directx_Jun2010_redist.exe'
$Vc2010Url = 'https://download.microsoft.com/download/1/6/5/165255E7-1014-4D0A-B094-B6A430A6BFFC/vcredist_x86.exe'
$Vc2013Url = 'https://download.microsoft.com/download/2/E/6/2E61CFA4-993B-4DD4-91DA-3737CD5CD6E3/vcredist_x86.exe'
$SteamUrl = 'https://cdn.cloudflare.steamstatic.com/client/installer/SteamSetup.exe'
$SteamExe = 'C:\Program Files (x86)\Steam\steam.exe'
$WorkDir = Join-Path $env:TEMP 'mablackguards-base-install'

function Test-IsAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-MissingRuntimeNames {
    $wow = Join-Path $env:WINDIR 'SysWOW64'
    $missing = New-Object System.Collections.Generic.List[string]
    foreach ($name in @('d3dx9_43.dll', 'xinput1_3.dll', 'XAudio2_7.dll', 'X3DAudio1_7.dll')) {
        if (-not (Test-Path (Join-Path $wow $name))) { [void]$missing.Add($name) }
    }
    if (-not (Test-Path (Join-Path $wow 'msvcr100.dll'))) { [void]$missing.Add('Visual C++ 2010 x86') }
    if (-not (Test-Path (Join-Path $wow 'msvcr120.dll'))) { [void]$missing.Add('Visual C++ 2013 x86') }
    return $missing
}

function Save-Download([string]$Url, [string]$Path) {
    Write-Host "Downloading $Url"
    & curl.exe -L --fail --retry 3 --retry-delay 2 -o $Path $Url
    if ($LASTEXITCODE -ne 0) { throw "Download failed: $Url" }
    if (-not (Test-Path $Path)) { throw "Download failed: $Url" }
}

function ConvertTo-SingleQuoted([string]$Value) {
    return "'" + ($Value -replace "'", "''") + "'"
}

function Start-Installer([string]$Path, [string[]]$ArgumentList) {
    if (Test-IsAdmin) {
        $process = Start-Process -FilePath $Path -ArgumentList $ArgumentList -Wait -PassThru
        return $process.ExitCode
    }

    $id = [guid]::NewGuid().ToString('N')
    $scriptPath = Join-Path $env:TEMP ("mablackguards-elev-$id.ps1")
    $codePath = Join-Path $env:TEMP ("mablackguards-elev-$id.code")
    $logPath = Join-Path $env:TEMP ("mablackguards-elev-$id.log")
    $argList = ($ArgumentList | ForEach-Object { ConvertTo-SingleQuoted $_ }) -join ', '
    $script = @"
`$ErrorActionPreference = 'Stop'
try {
    `$process = Start-Process -FilePath $(ConvertTo-SingleQuoted $Path) -ArgumentList @($argList) -Wait -PassThru
    [System.IO.File]::WriteAllText($(ConvertTo-SingleQuoted $codePath), [string]`$process.ExitCode)
    exit 0
} catch {
    [System.IO.File]::WriteAllText($(ConvertTo-SingleQuoted $logPath), `$_.Exception.Message)
    [System.IO.File]::WriteAllText($(ConvertTo-SingleQuoted $codePath), '1')
    exit 1
}
"@
    $utf8 = New-Object System.Text.UTF8Encoding $false
    [System.IO.File]::WriteAllText($scriptPath, $script, $utf8)
    if (Test-Path $codePath) { Remove-Item $codePath -Force }
    $elevated = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $scriptPath) -Verb RunAs -Wait -PassThru
    if (-not (Test-Path $codePath)) {
        throw "Elevated installer wrote no exit code. Wrapper exit: $($elevated.ExitCode)"
    }
    $codeText = [System.IO.File]::ReadAllText($codePath).Trim()
    $code = 0
    if (-not [int]::TryParse($codeText, [ref]$code)) {
        throw "Elevated installer wrote an unreadable exit code: $codeText"
    }
    if ($elevated.ExitCode -ne 0 -and $code -eq 0) {
        throw "Elevated installer wrapper failed with exit code $($elevated.ExitCode)"
    }
    return $code
}

function Assert-ValveInstaller([string]$Path) {
    $signature = Get-AuthenticodeSignature -FilePath $Path
    if ($signature.Status -ne 'Valid') {
        throw "Steam installer signature is $($signature.Status)."
    }
    $subject = [string]$signature.SignerCertificate.Subject
    if ($subject -notmatch 'Valve') {
        throw "Steam installer is not signed by Valve: $subject"
    }
}

New-Item -ItemType Directory -Force -Path $WorkDir | Out-Null

$missing = @(Get-MissingRuntimeNames)
if ($missing.Count -eq 0) {
    Write-Host 'Required 32-bit runtimes are already present.'
} else {
    Write-Host ('Missing runtimes: ' + ($missing -join ', '))
    $needDirectX = $false
    foreach ($name in @('d3dx9_43.dll', 'xinput1_3.dll', 'XAudio2_7.dll', 'X3DAudio1_7.dll')) {
        if ($missing -contains $name) { $needDirectX = $true }
    }

    if ($needDirectX) {
        $dxExe = Join-Path $WorkDir 'directx_Jun2010_redist.exe'
        $dxDir = Join-Path $WorkDir 'dxredist'
        Save-Download $DirectXUrl $dxExe
        if (Test-Path $dxDir) { Remove-Item $dxDir -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $dxDir | Out-Null
        $extractCode = Start-Installer $dxExe @('/Q', "/T:$dxDir")
        if ($extractCode -ne 0) { throw "DirectX extract failed with exit code $extractCode" }
        $setup = Join-Path $dxDir 'DXSETUP.exe'
        if (-not (Test-Path $setup)) { throw 'DXSETUP.exe was not extracted.' }
        $installCode = Start-Installer $setup @('/silent')
        if ($installCode -ne 0) { throw "DirectX setup failed with exit code $installCode" }
    }

    if ($missing -contains 'Visual C++ 2010 x86') {
        $vc = Join-Path $WorkDir 'vcredist2010_x86.exe'
        Save-Download $Vc2010Url $vc
        $installCode = Start-Installer $vc @('/q', '/norestart')
        if ($installCode -ne 0 -and $installCode -ne 3010) {
            throw "Visual C++ 2010 install failed with exit code $installCode"
        }
    }

    if ($missing -contains 'Visual C++ 2013 x86') {
        $vc = Join-Path $WorkDir 'vcredist2013_x86.exe'
        Save-Download $Vc2013Url $vc
        $installCode = Start-Installer $vc @('/install', '/quiet', '/norestart')
        if ($installCode -ne 0 -and $installCode -ne 3010) {
            throw "Visual C++ 2013 install failed with exit code $installCode"
        }
    }

    $stillMissing = @(Get-MissingRuntimeNames)
    if ($stillMissing.Count -gt 0) {
        throw ('Runtime install finished, but these are still missing: ' + ($stillMissing -join ', '))
    }
    Write-Host 'Required 32-bit runtimes are installed.'
}

if (Test-Path $SteamExe) {
    Write-Host "Steam is already installed at $SteamExe"
} else {
    $steamSetup = Join-Path $WorkDir 'SteamSetup.exe'
    Save-Download $SteamUrl $steamSetup
    Assert-ValveInstaller $steamSetup
    $steamCode = Start-Installer $steamSetup @('/S')
    if ($steamCode -ne 0) { throw "Steam setup failed with exit code $steamCode" }
    if (-not (Test-Path $SteamExe)) { throw "Steam setup finished, but $SteamExe is missing." }
    Write-Host "Steam installed at $SteamExe"
}

. (Join-Path $PSScriptRoot 'steam-client.ps1')
Complete-SteamClientInstall

Write-Host 'Base install complete. Steam sign-in and the Blackguards 2 download stay outside this script.'
exit 0
