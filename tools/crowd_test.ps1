<#
.SYNOPSIS
Measures how fast the game runs with a crowd on screen, and compares with the last run.

.DESCRIPTION
Builds optimized C#, like a shipped game, runs the crowd scene at 1280x800 without a frame cap,
prints a table and saves every frame time with the hardware and commit under artifacts/crowd-test.
The normal build is restored afterwards. Takes about a minute. Leave the PC alone meanwhile.
A desktop run finds problems. Only a real Steam Deck can pass or fail the Steam Deck targets.

.EXAMPLE
pwsh -NoProfile -File tools/crowd_test.ps1
pwsh -NoProfile -File tools/crowd_test.ps1 -Gpu 1
pwsh -NoProfile -File tools/crowd_test.ps1 -Quick
pwsh -NoProfile -File tools/crowd_test.ps1 -HighLighting
pwsh -NoProfile -File tools/crowd_test.ps1 -UltraLighting
#>
param(
    # A second graphics chip, such as the one built into the processor. Godot lists them from 0.
    [int]$Gpu = -1,
    # A few frames per row, to check the test itself. The numbers mean nothing.
    [switch]$Quick,
    [switch]$HighLighting,
    [switch]$UltraLighting
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$Project = Join-Path $RepoRoot "game\Stratezone.csproj"

function Invoke-Build([string[]]$Options) {
    $output = & dotnet build $Project --no-incremental -v quiet -nologo @Options 2>&1
    if ($LASTEXITCODE -ne 0) { $output | ForEach-Object { Write-Host $_ }; throw "The C# build failed." }
}

$launch = @{ Check = $true; TimeoutSeconds = 900; Script = "res://../tools/crowd_test.gd" }
$options = @()
if ($Quick) { $options += "--quick" }
if ($HighLighting -and $UltraLighting) { throw "Choose either High or Ultra." }
if ($HighLighting) { $options += "--high-lighting" }
if ($UltraLighting) { $options += "--ultra-lighting" }
if ($options.Count) { $launch.UserArgsJson = ConvertTo-Json -InputObject $options -Compress }
if ($Gpu -ge 0) { $launch.GodotArgs = @("--gpu-index", "$Gpu") }

$code = 1
try {
    Invoke-Build @("-p:Optimize=true")
    # Restarting the mission logs its map every time. That is noise here.
    & (Join-Path $PSScriptRoot "godot.ps1") @launch 6>&1 |
        Where-Object { "$_" -notmatch "^\[MapEditor:Info\]" } | ForEach-Object { Write-Host $_ }
    $code = $LASTEXITCODE
}
finally {
    Invoke-Build @()
}
exit $code
