<#
.SYNOPSIS
Check the Stratezone Blender build or run a background script from the repository root.
.EXAMPLE
& ./tools/blender.ps1 -Which
.EXAMPLE
& ./tools/blender.ps1 -Script tools/art/verify_rifleman_stance.py -Blend art/units/infantry_rts/rifleman_rts.blend
#>
[CmdletBinding(DefaultParameterSetName = 'Run')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Which')]
    [switch]$Which,
    [Parameter(Mandatory, ParameterSetName = 'Run')]
    [string]$Script,
    [Parameter(ParameterSetName = 'Run')]
    [string]$Blend,
    [Parameter(ParameterSetName = 'Run')]
    [string[]]$ScriptArgs = @()
)

$ErrorActionPreference = 'Stop'
$PinnedVersion = '5.3.1'
$Blender = $env:BLENDER_EXE
if (-not $Blender) {
    $series = ([version]$PinnedVersion).ToString(2)
    $Blender = Join-Path $env:ProgramFiles "Blender Foundation\Blender $series\blender.exe"
}
if (-not (Test-Path -LiteralPath $Blender -PathType Leaf)) {
    throw "Blender $PinnedVersion is required. Set BLENDER_EXE to its executable. Missing $Blender"
}
$Blender = (Resolve-Path -LiteralPath $Blender).ProviderPath
$versionOutput = @(& $Blender --version)
if ($LASTEXITCODE -ne 0 -or $versionOutput[0] -ne "Blender $PinnedVersion") {
    throw "Expected Blender $PinnedVersion. '$Blender' reported '$($versionOutput[0])'."
}
if ($Which) {
    Write-Output "Blender $PinnedVersion ($Blender)"
    return
}

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $options = @('--background', '--factory-startup', '--disable-autoexec', '--python-exit-code', '1')
    if ($Blend) {
        $options += (Resolve-Path -LiteralPath $Blend).ProviderPath
    }
    $options += @('--python', (Resolve-Path -LiteralPath $Script).ProviderPath)
    if ($ScriptArgs.Count) {
        $options += '--'
        $options += $ScriptArgs
    }
    & $Blender @options
    if ($LASTEXITCODE -ne 0) {
        throw "Blender failed running '$Script' (exit $LASTEXITCODE)."
    }
}
finally {
    Pop-Location
}
