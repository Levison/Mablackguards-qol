# Builds the install zip and the downloader CMD into dist\.
# Uses the game assemblies when -GameDir is passed. Otherwise compiles against refs\.
param(
    [string]$GameDir = ""
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $repo 'dist'
$stage = Join-Path $dist 'Mablackguards-qol'
$cache = Join-Path $dist 'cache'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$bepinexName = 'BepInEx_win_x86_5.4.23.6.zip'
$bepinexUrl = 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x86_5.4.23.6.zip'
$bepinexSha = 'A4024DAFACA5D3784097E34B3C2921415030C0B461E52F30053ED8914BE9622D'

if (-not (Test-Path $csc)) {
    throw "C# compiler not found: $csc"
}

if (Test-Path $dist) {
    Get-ChildItem $dist -Force | Where-Object { $_.Name -ne 'cache' } | Remove-Item -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $stage, $cache, (Join-Path $stage 'scripts'), (Join-Path $stage 'payload\plugins'), (Join-Path $stage 'payload\tools') | Out-Null

$zipPath = Join-Path $cache $bepinexName
if (-not (Test-Path $zipPath)) {
    Write-Host "Downloading $bepinexName"
    & curl.exe -L --fail --retry 3 -o $zipPath $bepinexUrl
    if ($LASTEXITCODE -ne 0) { throw 'BepInEx download failed' }
}
$hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash
if ($hash -ne $bepinexSha) {
    throw "BepInEx SHA256 mismatch. Expected $bepinexSha, got $hash"
}

$bepinexExtract = Join-Path $cache 'bepinex'
if (Test-Path $bepinexExtract) { Remove-Item $bepinexExtract -Recurse -Force }
New-Item -ItemType Directory -Force -Path $bepinexExtract | Out-Null
& tar.exe -xf $zipPath -C $bepinexExtract
if ($LASTEXITCODE -ne 0) { throw 'BepInEx extract failed' }

$bepinexDll = Join-Path $bepinexExtract 'BepInEx\core\BepInEx.dll'
$cecilDll = Join-Path $bepinexExtract 'BepInEx\core\Mono.Cecil.dll'
$pluginDir = Join-Path $stage 'payload\plugins'
$patcherOut = Join-Path $stage 'payload\tools\PatchBepInExThreading.exe'
$retargetOut = Join-Path $cache 'RetargetPluginRefs.exe'
$verifyOut = Join-Path $cache 'VerifyPluginRefs.exe'
$stubDir = Join-Path $cache 'refs'
New-Item -ItemType Directory -Force -Path $stubDir | Out-Null

$managed = $null
if ($GameDir -and (Test-Path (Join-Path $GameDir 'Blackguards 2_Data\Managed\UnityEngine.dll'))) {
    $managed = Join-Path $GameDir 'Blackguards 2_Data\Managed'
}

$plugins = @(
    @{
        Name = 'Mablackguards.BattleSpeed.dll'
        Sources = @(
            (Join-Path $repo 'src\Mablackguards.BattleSpeed\BattleSpeedPlugin.cs')
        )
    },
    @{
        Name = 'Mablackguards.CombatWalkSpeed.dll'
        Sources = @(
            (Join-Path $repo 'src\Mablackguards.CombatWalkDebug\CombatWalkSnapshot.cs'),
            (Join-Path $repo 'src\Mablackguards.CombatWalkDebug\CombatWalkWindow.cs'),
            (Join-Path $repo 'src\Mablackguards.CombatWalkSpeed\CombatWalkOptionsMenu.cs'),
            (Join-Path $repo 'src\Mablackguards.CombatWalkSpeed\CombatPlaybackSpeed.cs'),
            (Join-Path $repo 'src\Mablackguards.CombatWalkSpeed\CombatWalkSpeedPlugin.cs')
        )
    },
    @{
        Name = 'Mablackguards.SkipFrozenTurns.dll'
        Sources = @(
            (Join-Path $repo 'src\Mablackguards.SkipFrozenTurns\SkipFrozenTurnsOptionsMenu.cs'),
            (Join-Path $repo 'src\Mablackguards.SkipFrozenTurns\SkipFrozenTurnsPlugin.cs')
        )
    }
)

function Compile-Plugin([string]$OutPath, [string[]]$Sources, [string]$Mscorlib, [string]$UnityEngine, [string]$SystemDll) {
    $cscArgs = @(
        '/nologo', '/noconfig', '/nostdlib', '/platform:x86', '/target:library',
        "/out:$OutPath",
        "/reference:$Mscorlib",
        "/reference:$UnityEngine",
        "/reference:$bepinexDll"
    )
    if ($SystemDll) { $cscArgs += "/reference:$SystemDll" }
    if (-not $managed) { $cscArgs += '/nowarn:1684' }
    $cscArgs += $Sources
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0) { throw "Plugin compile failed: $OutPath" }
}

if ($managed) {
    Write-Host "Compiling plugins against game assemblies in $managed"
    foreach ($plugin in $plugins) {
        Compile-Plugin (Join-Path $pluginDir $plugin.Name) $plugin.Sources `
            (Join-Path $managed 'mscorlib.dll') `
            (Join-Path $managed 'UnityEngine.dll') `
            (Join-Path $managed 'System.dll')
    }
} else {
    Write-Host 'Compiling plugins against release reference stubs'
    & $csc /nologo /noconfig /nostdlib /target:library "/out:$(Join-Path $stubDir 'mscorlib.dll')" (Join-Path $repo 'refs\mscorlib.cs')
    if ($LASTEXITCODE -ne 0) { throw 'mscorlib stub compile failed' }
    & $csc /nologo /noconfig /nostdlib /target:library "/out:$(Join-Path $stubDir 'UnityEngine.dll')" "/reference:$(Join-Path $stubDir 'mscorlib.dll')" (Join-Path $repo 'refs\UnityEngine.cs')
    if ($LASTEXITCODE -ne 0) { throw 'UnityEngine stub compile failed' }
    foreach ($plugin in $plugins) {
        Compile-Plugin (Join-Path $pluginDir $plugin.Name) $plugin.Sources `
            (Join-Path $stubDir 'mscorlib.dll') `
            (Join-Path $stubDir 'UnityEngine.dll') `
            $null
    }
}

& $csc /nologo /platform:x86 /target:exe "/out:$patcherOut" "/reference:$cecilDll" (Join-Path $repo 'tools\PatchBepInExThreading.cs')
if ($LASTEXITCODE -ne 0) { throw 'Patcher compile failed' }
Copy-Item $cecilDll (Join-Path $stage 'payload\tools\Mono.Cecil.dll') -Force

& $csc /nologo /platform:x86 /target:exe "/out:$verifyOut" "/reference:$cecilDll" (Join-Path $repo 'tools\VerifyPluginRefs.cs')
if ($LASTEXITCODE -ne 0) { throw 'Plugin reference verifier compile failed' }
Copy-Item $cecilDll (Join-Path $cache 'Mono.Cecil.dll') -Force

if (-not $managed) {
    & $csc /nologo /platform:x86 /target:exe "/out:$retargetOut" "/reference:$cecilDll" (Join-Path $repo 'tools\RetargetPluginRefs.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Retarget tool compile failed' }
    foreach ($plugin in $plugins) {
        & $retargetOut (Join-Path $pluginDir $plugin.Name)
        if ($LASTEXITCODE -ne 0) { throw "Plugin retarget failed: $($plugin.Name)" }
    }
}

$verifyArgs = @(
    '--mscorlib-types', (Join-Path $repo 'refs\runtime-mscorlib-types.txt'),
    '--unityengine-types', (Join-Path $repo 'refs\runtime-unityengine-types.txt'),
    '--bepinex', $bepinexDll
)
if ($managed) {
    $verifyArgs += @('--resolve-dir', $managed)
} else {
    $verifyArgs += @(
        '--resolve-dir', $stubDir,
        '--stub-mscorlib', (Join-Path $stubDir 'mscorlib.dll'),
        '--stub-unityengine', (Join-Path $stubDir 'UnityEngine.dll')
    )
}
foreach ($plugin in $plugins) {
    $verifyArgs += (Join-Path $pluginDir $plugin.Name)
}
& $verifyOut @verifyArgs
if ($LASTEXITCODE -ne 0) { throw 'Plugin reference verification failed' }

Copy-Item (Join-Path $repo 'scripts\install.ps1') (Join-Path $stage 'scripts\install.ps1') -Force
Copy-Item (Join-Path $repo 'scripts\install.cmd') (Join-Path $stage 'install.cmd') -Force
Copy-Item (Join-Path $repo 'Install-Mablackguards.cmd') (Join-Path $dist 'Install-Mablackguards.cmd') -Force

$releaseZip = Join-Path $dist 'Mablackguards-qol.zip'
if (Test-Path $releaseZip) { Remove-Item $releaseZip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $releaseZip)

$shaLines = @()
foreach ($name in @('Install-Mablackguards.cmd', 'Mablackguards-qol.zip')) {
    $file = Join-Path $dist $name
    $shaLines += ((Get-FileHash $file -Algorithm SHA256).Hash + '  ' + $name)
}
$utf8 = New-Object System.Text.UTF8Encoding $false
[System.IO.File]::WriteAllLines((Join-Path $dist 'SHA256SUMS.txt'), $shaLines, $utf8)

Write-Host "Release files written to $dist"
Get-ChildItem $dist -File | Select-Object Name, Length
