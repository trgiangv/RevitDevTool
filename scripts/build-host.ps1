<#
.SYNOPSIS
    Stop the selected host years, then build those hosts.
.DESCRIPTION
    For each year, stops only the Revit or AutoCAD process whose install folder
    matches that product and year. Other running years stay up.
    One host builds that host project. Both hosts build RevitDevTool.slnx once
    for the year, which deploys both add-ins.
    After the deploy, packs the local TestAdapter package into output/nettest
    when it is missing or older than its sources.
.PARAMETER HostApp
    Revit, AutoCAD, or both. Required.
.PARAMETER Year
    One or more Autodesk years (2022-2027), or all. Required.
.PARAMETER Mode
    Debug or Release. Default is Release.
.EXAMPLE
    scripts/build-host.ps1 -HostApp Revit -Year 2025 -Mode Debug
    scripts/build-host.ps1 -HostApp Revit,AutoCAD -Year 2025,2026
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string[]]$HostApp,

    [string[]]$Year,

    [ValidateSet("Debug", "Release")]
    [string]$Mode = "Release"
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot '_lib.ps1')
Assert-RepoRoot

$allowedHosts = @("Revit", "AutoCAD")
$allowedYears = @("2022", "2023", "2024", "2025", "2026", "2027")
$hosts = @($HostApp | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ } | Select-Object -Unique)
$years = @($Year | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ } | Select-Object -Unique)

if ($hosts.Count -eq 0 -or $years.Count -eq 0) {
    throw "Name both -HostApp and -Year, for example: scripts/build-host.ps1 -HostApp Revit -Year 2026"
}

foreach ($app in $hosts) {
    if ($allowedHosts -notcontains $app) {
        throw "HostApp must be Revit or AutoCAD. Got '$app'."
    }
}

if ($years -contains "all") {
    $years = $allowedYears
}
else {
    foreach ($hostYear in $years) {
        if ($allowedYears -notcontains $hostYear) {
            throw "Year must be 2022-2027 or all. Got '$hostYear'."
        }
    }
}

function Stop-HostYear {
    [CmdletBinding(SupportsShouldProcess)]
    param(
        [string]$App,
        [string]$HostYear
    )
    $processName = if ($App -eq "Revit") { "Revit" } else { "acad" }
    $productFolder = "$App $HostYear"
    $matching = @()
    $untouched = @()

    foreach ($process in @(Get-Process -Name $processName -ErrorAction SilentlyContinue)) {
        $folder = try { Split-Path -Leaf (Split-Path -Parent $process.Path) } catch { $null }
        if ([string]::Equals($folder, $productFolder, [StringComparison]::OrdinalIgnoreCase)) {
            $matching += $process
        }
        else {
            $untouched += $process
        }
    }

    if ($untouched.Count -gt 0) {
        Write-Output "Leaving other $App versions untouched (PID: $($untouched.Id -join ', '))."
    }

    if ($matching.Count -eq 0) {
        Write-Output "$App $HostYear is not running."
        return
    }

    foreach ($process in $matching) {
        if ($PSCmdlet.ShouldProcess("$($process.Path) (PID $($process.Id))", "Stop $App $HostYear")) {
            Stop-Process -Id $process.Id -Force
            $process.WaitForExit(10000) | Out-Null
            Write-Output "Stopped $App $HostYear (PID $($process.Id))."
        }
    }
}

function Build-HostYear {
    [CmdletBinding(SupportsShouldProcess)]
    param([string]$HostYear)
    $configuration = "$Mode.Autodesk.$HostYear"
    if ($hosts.Count -ge 2) {
        $project = Join-RepoPath 'RevitDevTool.slnx'
    }
    elseif ($hosts[0] -eq "Revit") {
        $project = Join-RepoPath 'source/RevitDevTool/RevitDevTool.csproj'
    }
    else {
        $project = Join-RepoPath 'source/AcadDevTool/ACadDevTool.csproj'
    }

    if ($PSCmdlet.ShouldProcess($project, "dotnet build -c $configuration")) {
        dotnet build $project -c $configuration
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}

function Get-AdapterSourceTime {
    $inSection = $false
    $paths = @(foreach ($line in Get-Content -LiteralPath (Join-RepoPath '.github/product-paths.yml')) {
            if ($line -match '^(\S+):$') { $inSection = $Matches[1] -eq 'nettest' }
            elseif ($inSection -and $line -match "'((?:source/|props/|Directory\.)[^']*?)(?:/\*\*)?'") { $Matches[1] }
        })
    if ($paths.Count -eq 0) { throw "No nettest source paths in .github/product-paths.yml." }

    $root = Join-RepoPath '.'
    $commit = git -C $root log -1 --format=%ct -- @paths
    $changed = @(git -C $root diff --name-only HEAD -- @paths) + @(git -C $root ls-files --others --exclude-standard -- @paths)
    $times = @([DateTimeOffset]::FromUnixTimeSeconds([long]$commit).UtcDateTime)
    $times += $changed | ForEach-Object { Join-RepoPath $_ } | Where-Object { Test-Path -LiteralPath $_ } |
        ForEach-Object { (Get-Item -LiteralPath $_ -Force).LastWriteTimeUtc }
    return $times | Sort-Object -Descending | Select-Object -First 1
}

function Update-AdapterPackage {
    [CmdletBinding(SupportsShouldProcess)]
    param()
    $package = Get-ChildItem -Path (Join-RepoPath 'output/nettest/RevitDevTool.TestAdapter.*.nupkg') -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1

    if ($package -and $package.LastWriteTimeUtc -ge (Get-AdapterSourceTime)) {
        Write-Output "TestAdapter package is current: $($package.Name)."
        return
    }

    $reason = if ($package) { "$($package.Name) is older than its sources" } else { "output/nettest has none" }
    Write-Output "Packing the TestAdapter package: $reason."
    if ($PSCmdlet.ShouldProcess('output/nettest', 'dotnet run --project build -- pack nettest')) {
        dotnet run --project (Join-RepoPath 'build') -- pack nettest
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}

foreach ($hostYear in $years) {
    foreach ($app in $hosts) {
        Stop-HostYear -App $app -HostYear $hostYear
    }
    Build-HostYear -HostYear $hostYear
}
Update-AdapterPackage
