<#
.SYNOPSIS
    Publishes Native AOT-enabled ScratchGround applications for Windows.

.DESCRIPTION
    Runs `dotnet publish` for Native AOT-ready projects in the repository
    (ScratchGround.Consumer, ScratchGround.Dock, and ScratchGround.Emoter). PublishAot is configured
    locally in each project file rather than passed globally so that the
    netstandard2.0 analyzer project is not affected (NETSDK1207).

.PARAMETER Project
    Target project(s) to publish: All, Dock, Emoter, or Consumer. Defaults to All.

.PARAMETER Configuration
    Build configuration (Release or Debug). Defaults to Release.

.PARAMETER Runtime
    Target Windows runtime identifier. Defaults to win-x64.

.PARAMETER OutputDir
    Optional custom output directory. When omitted, outputs are placed under
    the solution root at .\Publish\<Project>.

.PARAMETER Clean
    Removes the target publish directory before publishing.

.PARAMETER RunConsumer
    Runs the published ScratchGround.Consumer.exe after publishing to verify
    end-to-end Native AOT execution.

.EXAMPLE
    .\publish.ps1

.EXAMPLE
    .\publish.ps1 Dock

.EXAMPLE
    .\publish.ps1 Consumer -RunConsumer

.EXAMPLE
    .\publish.ps1 Dock -OutputDir .\dist\dock -Clean
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('All', 'Dock', 'Emoter', 'Consumer')]
    [string[]]$Project = @('All'),

    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',

    [string]$Runtime = 'win-x64',

    [string]$OutputDir,

    [switch]$Clean,

    [switch]$RunConsumer
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = $PSScriptRoot
$defaultPublishRoot = Join-Path $repoRoot 'Publish'
$useDefaultRoot = [string]::IsNullOrWhiteSpace($OutputDir)
$projectMap = [ordered]@{
    Consumer = 'ScratchGround.Consumer'
    Dock     = 'ScratchGround.Dock'
    Emoter   = 'ScratchGround.Emoter'
}

$targets = [System.Collections.Generic.List[string]]::new()
foreach ($item in $Project) {
    if ($item -eq 'All') {
        foreach ($key in $projectMap.Keys) {
            if (-not $targets.Contains($key)) {
                $targets.Add($key)
            }
        }
    }
    elseif (-not $targets.Contains($item)) {
        $targets.Add($item)
    }
}

$results = [System.Collections.Generic.List[pscustomobject]]::new()

foreach ($key in $targets) {
    $projectName = $projectMap[$key]
    $csprojPath = Join-Path $repoRoot (Join-Path $projectName "$projectName.csproj")
    if (-not (Test-Path -LiteralPath $csprojPath)) {
        throw "Project file not found: $csprojPath"
    }

    if ($useDefaultRoot) {
        $publishDir = Join-Path $defaultPublishRoot $projectName
    }
    else {
        $resolvedOutputDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) {
            $OutputDir
        }
        else {
            [System.IO.Path]::GetFullPath((Join-Path (Get-Location).ProviderPath $OutputDir))
        }

        $publishDir = if ($targets.Count -gt 1) {
            Join-Path $resolvedOutputDir $projectName
        }
        else {
            $resolvedOutputDir
        }
    }

    if ($Clean -and (Test-Path -LiteralPath $publishDir)) {
        Write-Host "Cleaning $publishDir..." -ForegroundColor DarkGray
        Remove-Item -LiteralPath $publishDir -Recurse -Force
    }

    $publishArgs = @(
        'publish', $csprojPath,
        '-c', $Configuration,
        '-r', $Runtime,
        '-o', $publishDir
    )

    Write-Host "`nPublishing $projectName ($Configuration, $Runtime, Native AOT)..." -ForegroundColor Cyan
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed for $projectName with exit code $LASTEXITCODE."
    }

    $exePath = Join-Path $publishDir "$projectName.exe"
    $clayDllPath = Join-Path $publishDir 'Clay.dll'
    if (-not (Test-Path -LiteralPath $exePath)) {
        throw "Expected executable was not produced: $exePath"
    }
    if (-not (Test-Path -LiteralPath $clayDllPath)) {
        throw "Expected native dependency was not produced: $clayDllPath"
    }

    $displayOutput = if ($publishDir.StartsWith($repoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        $publishDir.Substring($repoRoot.Length).TrimStart('\', '/')
    }
    else {
        $publishDir
    }

    $exeSizeMb = [math]::Round((Get-Item -LiteralPath $exePath).Length / 1MB, 2)
    $claySizeMb = [math]::Round((Get-Item -LiteralPath $clayDllPath).Length / 1MB, 2)
    $results.Add([pscustomobject]@{
        Project = $projectName
        ExeMB   = $exeSizeMb
        ClayMB  = $claySizeMb
        Output  = $displayOutput
    })

    if ($RunConsumer -and $key -eq 'Consumer') {
        Write-Host "Running published $projectName.exe..." -ForegroundColor Cyan
        & $exePath
        if ($LASTEXITCODE -ne 0) {
            throw "$projectName.exe failed with exit code $LASTEXITCODE."
        }
    }
}

Write-Host "`nPublish summary:" -ForegroundColor Green
$results | Format-Table -AutoSize -Wrap
