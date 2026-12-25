<#
.SYNOPSIS
Single entry point for launching Godot against the Stratezone project.

.DESCRIPTION
Resolves a stable Godot .NET (Mono) console executable in the reviewed 4.7 series.
The editor and the project's Godot.NET.Sdk can use different patch releases.
A non-Mono Godot prints "No loader found for resource: ...cs" but still exits 0,
so headless modes here also scan the output for engine errors and fail loudly.

Resolution: $env:GODOT_EXE when set (authoritative), otherwise WinGet Mono packages,
then godot/godot4 on PATH. The same compatibility checks apply to every candidate.

.EXAMPLE
pwsh -NoProfile -File tools/godot.ps1 -Which
pwsh -NoProfile -File tools/godot.ps1 -Smoke
pwsh -NoProfile -File tools/godot.ps1 -Import
pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_fixed_step_presentation.gd
pwsh -NoProfile -File tools/godot.ps1 --path game
#>
param(
    # Print the resolved executable and version, then exit.
    [switch]$Which,
    # Headless run of the main scene for -Frames frames; fails on engine errors.
    [switch]$Smoke,
    [int]$Frames = 120,
    # Headless editor import pass (refreshes .godot/ and missing .uid files); fails on engine errors.
    [switch]$Import,
    # Scan an explicit verification run, including custom scripts and rendered captures.
    [switch]$Check,
    [ValidateRange(1, 1800)]
    [int]$TimeoutSeconds = 120,
    [switch]$Headless,
    # Test a Windows release produced by the Deck pipeline with the same log checks.
    [string]$ExportedGame,
    [ValidateSet("Deck Linux", "Deck Windows")]
    [string]$ExportPreset,
    [string]$ExportPath,
    [string]$Script,
    # A JSON string array avoids PowerShell treating Godot's standalone -- as a parameter.
    [string]$UserArgsJson,
    # Anything else is passed straight to Godot. --path game is added when no --path is given.
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$GodotArgs
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$GameDir = Join-Path $RepoRoot "game"
$Csproj = Join-Path $GameDir "Stratezone.csproj"
# Changing the SDK alone must never opt the project into an unreviewed engine series.
$ReviewedSeries = '4.7'

# Patterns that mean the engine or C# layer failed even when the exit code is 0.
$ErrorPatterns = @(
    "No loader found for resource",
    "SCRIPT ERROR",
    "USER ERROR",
    "^\s*ERROR:",
    "Unhandled exception",
    "System\.[A-Za-z.]*Exception"
)

function Get-GodotSdkVersion {
    [xml]$project = Get-Content -LiteralPath $Csproj -Raw
    if ($project.Project.Sdk -notmatch '^Godot\.NET\.Sdk/([0-9]+\.[0-9]+(?:\.[0-9]+)?)$') {
        throw "Could not read the Godot.NET.Sdk version from $Csproj."
    }
    $sdk = $Matches[1]
    if (([version]$sdk).ToString(2) -ne $ReviewedSeries) {
        throw "Godot.NET.Sdk $sdk is outside the reviewed $ReviewedSeries.x series. A compatibility review is required before changing series."
    }
    return $sdk
}

function Get-GodotVersion {
    param([string]$Exe)
    try {
        $output = @(& $Exe --version 2>$null)
        if ($LASTEXITCODE -eq 0) { return ("$($output[0])").Trim() }
        return ""
    }
    catch {
        return ""
    }
}

function Get-Candidates {
    $candidates = New-Object System.Collections.Generic.List[string]
    if ($env:GODOT_EXE) {
        # An explicit override is authoritative. Never fall back to a different build.
        $candidates.Add($env:GODOT_EXE)
        return $candidates
    }
    if ($env:LOCALAPPDATA) {
        $wingetRoot = Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Packages"
        if (Test-Path -LiteralPath $wingetRoot) {
            Get-ChildItem -Path $wingetRoot -Directory -Filter "GodotEngine.GodotEngine.Mono_*" -ErrorAction SilentlyContinue |
                ForEach-Object {
                    Get-ChildItem -Path $_.FullName -Recurse -Filter "Godot_v*_mono_*_console.exe" -ErrorAction SilentlyContinue
                } |
                Sort-Object FullName -Descending |
                ForEach-Object { $candidates.Add($_.FullName) }
        }
    }
    foreach ($name in @("godot", "godot4")) {
        $found = Get-Command $name -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($found) {
            $candidates.Add($found.Source)
        }
    }
    return $candidates
}

function Resolve-Godot {
    $sdk = Get-GodotSdkVersion
    # Godot reports the initial release as 4.7.stable and patches as 4.7.N.stable.
    $supported = '^' + [regex]::Escape($ReviewedSeries) + '(?:\.[0-9]+)?\.stable\.mono(?:\.\S+)?$'
    $rejected = New-Object System.Collections.Generic.List[string]
    foreach ($candidate in (Get-Candidates)) {
        if (-not (Test-Path -LiteralPath $candidate)) {
            $rejected.Add("$candidate (missing)")
            continue
        }
        $version = Get-GodotVersion -Exe $candidate
        if ($version -match $supported) {
            return [pscustomobject]@{ Exe = $candidate; Version = $version; Sdk = $sdk }
        }
        $rejected.Add("$candidate -> '$version' (expected stable Godot .NET $ReviewedSeries.x)")
    }

    Write-Host "No compatible stable Godot .NET $ReviewedSeries.x build was found."
    if ($rejected.Count -gt 0) {
        Write-Host "Rejected candidates:"
        $rejected | ForEach-Object { Write-Host "  - $_" }
    }
    Write-Host "Godot 4.8 and later require a compatibility review before adoption."
    Write-Host "Install stable Godot .NET $ReviewedSeries.x or set GODOT_EXE to its *_console.exe."
    exit 2
}

function Invoke-ScannedGodot {
    param(
        [string]$Exe,
        [string[]]$Arguments,
        [string]$Label
    )
    $esc = [char]27
    $lines = New-Object System.Collections.Generic.List[string]
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $Exe
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    if ($startInfo.PSObject.Properties.Name -contains "ArgumentList") {
        foreach ($argument in $Arguments) { $startInfo.ArgumentList.Add($argument) }
    }
    else {
        # Windows PowerShell 5.1 has no ArgumentList; quote for the native argv parser,
        # never for a shell. Double backslashes before quotes and at the closing quote.
        $quoted = foreach ($argument in $Arguments) {
            $escaped = [regex]::Replace($argument, '(\\*)"', '$1$1\"')
            $escaped = [regex]::Replace($escaped, '(\\+)$', '$1$1')
            '"' + $escaped + '"'
        }
        $startInfo.Arguments = $quoted -join " "
    }
    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $startInfo
    $timedOut = $false
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        [void]$process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $timedOut = $true
            if (-not $process.HasExited) {
                if ($PSVersionTable.PSEdition -eq "Core") { $process.Kill($true) }
                else { $process.Kill() }
            }
            [void]$process.WaitForExit(5000)
        }
        $exitCode = if ($process.HasExited) { $process.ExitCode } else { -1 }
        # An inherited pipe can outlive its parent. Never wait indefinitely for
        # ReadToEndAsync, even when the direct executable has already exited.
        $drainBudget = [Math]::Max(1, $TimeoutSeconds * 1000 - [int]$clock.ElapsedMilliseconds)
        $outputComplete = [System.Threading.Tasks.Task]::WaitAll(
            [System.Threading.Tasks.Task[]]@($stdout, $stderr), $drainBudget)
        if (-not $outputComplete) { $timedOut = $true }
        $outputs = @()
        if ($stdout.IsCompleted -and -not $stdout.IsFaulted) { $outputs += $stdout.Result }
        if ($stderr.IsCompleted -and -not $stderr.IsFaulted) { $outputs += $stderr.Result }
        foreach ($output in $outputs) {
            foreach ($rawLine in ($output -split "\r?\n")) {
                if ($rawLine.Length -eq 0) { continue }
                $line = $rawLine -replace "$esc\[[0-9;]*m", ""
                $lines.Add($line)
                Write-Host $line
            }
        }
    }
    finally {
        $process.Dispose()
    }

    $hits = @()
    foreach ($line in $lines) {
        foreach ($pattern in $ErrorPatterns) {
            if ($line -match $pattern) {
                $hits += $line.Trim()
                break
            }
        }
    }

    if ($timedOut -or $exitCode -ne 0 -or $hits.Count -gt 0) {
        Write-Host ""
        if ($timedOut) { Write-Host "Timed out after $TimeoutSeconds seconds." }
        Write-Host "FAIL: Godot $Label (exit code $exitCode, $($hits.Count) error line(s))."
        $hits | Select-Object -First 20 | ForEach-Object { Write-Host "  $_" }
        exit 1
    }
    Write-Host ""
    Write-Host "PASS: Godot $Label."
    exit 0
}

$godot = Resolve-Godot

if ($Which) {
    Write-Host "Godot: $($godot.Exe)"
    Write-Host "Version: $($godot.Version) (pin: Godot.NET.Sdk $($godot.Sdk))"
    Write-Host "Supported engines: stable Godot .NET $ReviewedSeries.x"
    exit 0
}

if ($Smoke) {
    Invoke-ScannedGodot -Exe $godot.Exe -Label "headless smoke ($Frames frames)" -Arguments @(
        "--headless", "--path", $GameDir, "--quit-after", "$Frames"
    )
}

if ($Import) {
    Invoke-ScannedGodot -Exe $godot.Exe -Label "headless import" -Arguments @(
        "--headless", "--path", $GameDir, "--import"
    )
}

$passThrough = @()
if ($ExportPreset) {
    if (-not $ExportPath) { throw "-ExportPreset requires -ExportPath." }
    Invoke-ScannedGodot -Exe $godot.Exe -Label "$ExportPreset export" -Arguments @(
        "--headless", "--path", $GameDir, "--export-release", $ExportPreset, $ExportPath
    )
}
if ($GodotArgs) {
    $passThrough = @($GodotArgs)
    # The first delimiter belongs to PowerShell pass-through; subsequent ones belong
    # to Godot and must reach OS.get_cmdline_user_args() unchanged.
    if ($passThrough[0] -eq "--") { $passThrough = @($passThrough | Select-Object -Skip 1) }
}
if ($ExportedGame) {
    if (-not $Check) { throw "-ExportedGame requires -Check." }
    $godot.Exe = (Resolve-Path -LiteralPath $ExportedGame).Path
}
elseif (-not ($passThrough -contains "--path")) {
    $passThrough = @("--path", $GameDir) + $passThrough
}
if ($Headless) { $passThrough += "--headless" }
# A check mixes its sound as usual but must not play a battle through the speakers.
elseif ($Check -and -not ($passThrough -contains "--audio-driver")) { $passThrough += @("--audio-driver", "Dummy") }
if ($Script) { $passThrough += @("--script", $Script) }
if ($UserArgsJson) {
    $parsedArgs = ConvertFrom-Json -InputObject $UserArgsJson
    if (-not $UserArgsJson.TrimStart().StartsWith("[")) { throw "UserArgsJson must be a JSON string array." }
    $userArgs = @($parsedArgs)
    foreach ($argument in $userArgs) {
        if ($argument -isnot [string]) { throw "UserArgsJson must contain only strings." }
    }
    $passThrough += @("--") + $userArgs
}
if ($Check) {
    Invoke-ScannedGodot -Exe $godot.Exe -Label "verification" -Arguments $passThrough
}
& $godot.Exe @passThrough
exit $LASTEXITCODE
