# Disassemble methods from a Blackguards 2 assembly without ILSpy or dnSpy.
# Example:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\dump-il.ps1 -Type MobileObject -Method get_speed
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\dump-il.ps1 -Type 'MobileObject+<WalkSection>c__Iterator8A' -Method MoveNext
param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Blackguards 2",
    [Parameter(Mandatory = $true)]
    [string]$Type,
    [string]$Method = 'MoveNext',
    [string]$Assembly = "Assembly-CSharp.dll",
    [string]$OutFile
)

$ErrorActionPreference = 'Stop'
$managed = Join-Path $GameDir 'Blackguards 2_Data\Managed'
$unity = Join-Path $managed 'UnityEngine.dll'
$asmPath = Join-Path $managed $Assembly
if (-not (Test-Path $unity)) { throw "UnityEngine.dll not found: $unity" }
if (-not (Test-Path $asmPath)) { throw "Assembly not found: $asmPath" }

[void][System.Reflection.Assembly]::LoadFrom($unity)
$asm = [System.Reflection.Assembly]::LoadFrom($asmPath)
$target = $asm.GetType($Type, $false)
if ($target -eq $null) {
    foreach ($candidate in $asm.GetTypes()) {
        if ($candidate.Name -eq $Type -or $candidate.FullName -eq $Type) {
            $target = $candidate
            break
        }
    }
}
if ($target -eq $null) { throw "Type not found: $Type" }

$out = New-Object System.Collections.Generic.List[string]
$flags = [System.Reflection.BindingFlags]'Public,NonPublic,Instance,Static,DeclaredOnly'

function Dump-Method($method) {
    $body = $method.GetMethodBody()
    if ($body -eq $null) { return }
    $il = $body.GetILAsByteArray()
    $script:out.Add(('METHOD ' + $method.DeclaringType.FullName + '::' + $method.Name + ' il=' + $il.Length))
    $module = $method.Module
    $i = 0
    while ($i -lt $il.Length) {
        $op = $il[$i]
        $size = 1
        if ($op -eq 0xFE) {
            $script:out.Add(('  {0:X4} FE {1:X2}' -f $i, $il[$i + 1]))
            $i += 2
            continue
        }

        $line = ('  {0:X4}' -f $i)
        if ($op -eq 0x28 -or $op -eq 0x6F -or $op -eq 0x73 -or $op -eq 0x7B -or $op -eq 0x7D -or $op -eq 0x7E -or $op -eq 0x80 -or $op -eq 0xD0) {
            $token = [BitConverter]::ToInt32($il, $i + 1)
            $size = 5
            try {
                if ($op -eq 0x7B) { $line += (' ldfld ' + $module.ResolveField($token).DeclaringType.Name + '::' + $module.ResolveField($token).Name) }
                elseif ($op -eq 0x7D) { $line += (' stfld ' + $module.ResolveField($token).DeclaringType.Name + '::' + $module.ResolveField($token).Name) }
                elseif ($op -eq 0x7E) { $line += (' ldsfld ' + $module.ResolveField($token).DeclaringType.Name + '::' + $module.ResolveField($token).Name) }
                elseif ($op -eq 0x80) { $line += (' stsfld ' + $module.ResolveField($token).DeclaringType.Name + '::' + $module.ResolveField($token).Name) }
                else {
                    $resolved = $module.ResolveMethod($token)
                    $kind = if ($op -eq 0x6F) { 'callvirt' } elseif ($op -eq 0x73) { 'newobj' } else { 'call' }
                    $line += (' ' + $kind + ' ' + $resolved.DeclaringType.Name + '::' + $resolved.Name)
                }
            } catch {
                $line += (' token ' + $token)
            }
        }
        elseif ($op -eq 0x22) {
            $size = 5
            $line += (' ldc.r4 ' + [BitConverter]::ToSingle($il, $i + 1))
        }
        elseif ($op -eq 0x20) {
            $size = 5
            $line += (' ldc.i4 ' + [BitConverter]::ToInt32($il, $i + 1))
        }
        elseif ($op -eq 0x1F) {
            $size = 2
            $line += (' ldc.i4.s ' + [int]$il[$i + 1])
        }
        elseif ($op -eq 0x02) { $line += ' ldarg.0' }
        elseif ($op -eq 0x03) { $line += ' ldarg.1' }
        elseif ($op -eq 0x04) { $line += ' ldarg.2' }
        elseif ($op -eq 0x06) { $line += ' ldloc.0' }
        elseif ($op -eq 0x07) { $line += ' ldloc.1' }
        elseif ($op -eq 0x0A) { $line += ' stloc.0' }
        elseif ($op -eq 0x0B) { $line += ' stloc.1' }
        elseif ($op -eq 0x14) { $line += ' ldnull' }
        elseif ($op -eq 0x16) { $line += ' ldc.i4.0' }
        elseif ($op -eq 0x17) { $line += ' ldc.i4.1' }
        elseif ($op -eq 0x2A) { $line += ' ret' }
        elseif ($op -eq 0x21) { $size = 9 }
        elseif ($op -eq 0x38 -or $op -eq 0x39 -or $op -eq 0x3A -or $op -eq 0x3B -or $op -eq 0x3C -or $op -eq 0x3D -or $op -eq 0x3E -or $op -eq 0x3F -or $op -eq 0x40 -or $op -eq 0x41 -or $op -eq 0x42 -or $op -eq 0x43 -or $op -eq 0x44 -or $op -eq 0x45) { $size = 5 }
        elseif ($op -eq 0x11 -or $op -eq 0x12 -or $op -eq 0x13 -or $op -eq 0x0E -or $op -eq 0x10 -or $op -eq 0x2B -or $op -eq 0x2C -or $op -eq 0x2D -or $op -eq 0x2E -or $op -eq 0x2F -or $op -eq 0x30 -or $op -eq 0x31 -or $op -eq 0x32 -or $op -eq 0x33 -or $op -eq 0x34 -or $op -eq 0x35 -or $op -eq 0x36 -or $op -eq 0x37) { $size = 2 }
        else { $line += (' op_{0:X2}' -f $op) }

        $script:out.Add($line)
        $i += $size
    }
}

$methods = @($target.GetMethods($flags) | Where-Object { $_.Name -eq $Method })
if ($methods.Count -eq 0) {
    $methods = @($target.GetMethods($flags) | Where-Object { $_.Name -match $Method })
}
$found = $false
foreach ($m in $methods) {
    Dump-Method $m
    $found = $true
}
if (-not $found) { throw "No methods matching '$Method' on $Type" }

if (-not $OutFile) {
    $out | ForEach-Object { Write-Output $_ }
} else {
    $out | Set-Content $OutFile -Encoding UTF8
    Write-Output ('wrote ' + $out.Count + ' lines to ' + $OutFile)
}
