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
    '--mscorlib-members', (Join-Path $repo 'refs\runtime-mscorlib-members.txt'),
    '--unityengine-members', (Join-Path $repo 'refs\runtime-unityengine-members.txt'),
    '--bepinex', $bepinexDll
)
if ($managed) {
    $verifyArgs += @('--resolve-dir', $managed)
} else {
    $verifyArgs += @(
        '--stub-mscorlib', (Join-Path $stubDir 'mscorlib.dll'),
        '--stub-unityengine', (Join-Path $stubDir 'UnityEngine.dll')
    )
}
foreach ($plugin in $plugins) {
    $verifyArgs += (Join-Path $pluginDir $plugin.Name)
}
& $verifyOut @verifyArgs
if ($LASTEXITCODE -ne 0) { throw 'Plugin reference verification failed' }

if (-not $managed) {
    # The previous stub declared Dictionary.GetEnumerator as returning IEnumerator<KeyValuePair<,>>.
    # That name exists on Unity 4, but the runtime signature returns Dictionary.Enumerator, so a
    # name-only check would miss the MissingMethodException. Rebuild one plugin against that
    # mismatched stub and require the verifier to reject it.
    $mismatchDir = Join-Path $cache 'enumerator-mismatch'
    if (Test-Path $mismatchDir) { Remove-Item $mismatchDir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $mismatchDir | Out-Null
    $badStubSource = Join-Path $mismatchDir 'mscorlib.cs'
    $stubText = [System.IO.File]::ReadAllText((Join-Path $repo 'refs\mscorlib.cs'))
    $dictionaryEnumerator = "        // Unity 4 / Mono 2.0 Dictionary<TKey,TValue>.GetEnumerator returns the nested`r`n        // Enumerator struct. Returning IEnumerator<KeyValuePair<TKey,TValue>> compiles`r`n        // against a modern stub shape and throws MissingMethodException in the game.`r`n        public Enumerator GetEnumerator() { return new Enumerator(); }"
    $dictionaryMismatch = "        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { return null; }"
    if ($stubText.IndexOf($dictionaryEnumerator) -lt 0) {
        $dictionaryEnumerator = $dictionaryEnumerator.Replace("`r`n", "`n")
    }
    if ($stubText.IndexOf($dictionaryEnumerator) -lt 0) {
        throw 'Could not find Dictionary.GetEnumerator in the mscorlib stub.'
    }
    $stubText = $stubText.Replace($dictionaryEnumerator, $dictionaryMismatch)
    if ($stubText -notmatch 'IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator') {
        throw 'Could not construct the mismatched Dictionary.GetEnumerator stub.'
    }
    $utf8 = New-Object System.Text.UTF8Encoding $false
    [System.IO.File]::WriteAllText($badStubSource, $stubText, $utf8)
    $badMscorlib = Join-Path $mismatchDir 'mscorlib.dll'
    $badUnity = Join-Path $mismatchDir 'UnityEngine.dll'
    $badPlugin = Join-Path $mismatchDir 'Mablackguards.CombatWalkSpeed.dll'
    & $csc /nologo /noconfig /nostdlib /target:library "/out:$badMscorlib" $badStubSource
    if ($LASTEXITCODE -ne 0) { throw 'Mismatched mscorlib stub compile failed' }
    & $csc /nologo /noconfig /nostdlib /target:library "/out:$badUnity" "/reference:$badMscorlib" (Join-Path $repo 'refs\UnityEngine.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Mismatched UnityEngine stub compile failed' }
    $walkPlugin = $plugins | Where-Object { $_.Name -eq 'Mablackguards.CombatWalkSpeed.dll' } | Select-Object -First 1
    Compile-Plugin $badPlugin $walkPlugin.Sources $badMscorlib $badUnity $null
    & $retargetOut $badPlugin
    if ($LASTEXITCODE -ne 0) { throw 'Mismatched plugin retarget failed' }
    $mismatchArgs = @(
        '--mscorlib-types', (Join-Path $repo 'refs\runtime-mscorlib-types.txt'),
        '--unityengine-types', (Join-Path $repo 'refs\runtime-unityengine-types.txt'),
        '--mscorlib-members', (Join-Path $repo 'refs\runtime-mscorlib-members.txt'),
        '--unityengine-members', (Join-Path $repo 'refs\runtime-unityengine-members.txt'),
        '--bepinex', $bepinexDll,
        '--stub-mscorlib', $badMscorlib,
        '--stub-unityengine', $badUnity,
        $badPlugin
    )
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $mismatchOutput = & $verifyOut @mismatchArgs 2>&1
    $mismatchExit = $LASTEXITCODE
    $ErrorActionPreference = $previousErrorAction
    $mismatchText = ($mismatchOutput | Out-String)
    if ($mismatchExit -eq 0) {
        throw 'Plugin reference verification accepted a mismatched Dictionary.GetEnumerator signature.'
    }
    if ($mismatchText -notmatch 'GetEnumerator') {
        throw "Verifier rejected the mismatched plugin, but the error did not mention GetEnumerator:`n$mismatchText"
    }
    Write-Host 'Verifier rejected the mismatched Dictionary.GetEnumerator signature.'
}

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
