# Dump fields, properties, and methods from Blackguards 2 assemblies.
# Example:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\dump-members.ps1 -Type MobileObject,ObjectAnimator
param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2",
    [string[]]$Type,
    [string]$Match,
    [string]$Assembly = "Assembly-CSharp.dll",
    [string]$OutFile
)

$ErrorActionPreference = 'Stop'
$managed = Join-Path $GameDir 'Blackguards 2_Data\Managed'
$unity = Join-Path $managed 'UnityEngine.dll'
$asmPath = Join-Path $managed $Assembly
if (-not (Test-Path $unity)) { throw "UnityEngine.dll not found: $unity" }
if (-not (Test-Path $asmPath)) { throw "Assembly not found: $asmPath" }
if (-not $Type -and -not $Match) { throw 'Pass -Type names and/or -Match a type-name pattern.' }

[void][System.Reflection.Assembly]::LoadFrom($unity)
$asm = [System.Reflection.Assembly]::LoadFrom($asmPath)
$flags = [System.Reflection.BindingFlags]'Public,NonPublic,Instance,Static,DeclaredOnly'
$out = New-Object System.Collections.Generic.List[string]

foreach ($t in $asm.GetTypes()) {
    $wanted = $false
    if ($Type) {
        foreach ($name in $Type) {
            if ($t.Name -eq $name -or $t.FullName -eq $name) { $wanted = $true; break }
        }
    }
    if (-not $wanted -and $Match -and ($t.Name -match $Match -or $t.FullName -match $Match)) {
        $wanted = $true
    }
    if (-not $wanted) { continue }

    $baseName = if ($t.BaseType) { $t.BaseType.FullName } else { '' }
    $out.Add(('TYPE ' + $t.FullName + ' base=' + $baseName))
    foreach ($p in $t.GetProperties($flags)) {
        $out.Add(('  P ' + $p.PropertyType.Name + ' ' + $p.Name + ' get=' + $p.CanRead + ' set=' + $p.CanWrite))
    }
    foreach ($f in $t.GetFields($flags)) {
        $out.Add(('  F ' + $f.FieldType.Name + ' ' + $f.Name))
    }
    foreach ($m in $t.GetMethods($flags)) {
        $params = ($m.GetParameters() | ForEach-Object { $_.ParameterType.Name + ' ' + $_.Name }) -join ', '
        $out.Add(('  M ' + $m.ReturnType.Name + ' ' + $m.Name + '(' + $params + ')'))
    }
}

if (-not $OutFile) {
    $out | ForEach-Object { Write-Output $_ }
} else {
    $out | Set-Content $OutFile -Encoding UTF8
    Write-Output ('wrote ' + $out.Count + ' lines to ' + $OutFile)
}
