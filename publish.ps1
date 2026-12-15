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

function Initialize-NativeAotVcTools {
    param(
        [Parameter(Mandatory)]
        [string]$TargetRuntime
    )

    $isArm64Target = $TargetRuntime -like '*-arm64'
    $isX86Target = $TargetRuntime -like '*-x86'
    $toolsSuffix = if ($isArm64Target) { 'ARM64' } else { 'x86.x64' }

    $vswherePath = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswherePath) {
        $detectedPath = & $vswherePath -latest -prerelease -products * -requires "Microsoft.VisualStudio.Component.VC.Tools.$toolsSuffix" -property installationPath 2>$null
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace(($detectedPath | Out-String))) {
            return $false
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($env:LIB) -and (Get-Command 'link.exe' -ErrorAction SilentlyContinue)) {
        Write-Host 'vswhere.exe did not locate VC++ tools; using existing MSVC environment.' -ForegroundColor Yellow
        return $true
    }

    $roots = @(
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio'),
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio')
    ) | Where-Object { Test-Path -LiteralPath $_ }

    $editionPriority = @('Enterprise', 'Professional', 'Community', 'Preview', 'Insiders', 'BuildTools')
    $vcvarsallPath = $null

    foreach ($root in $roots) {
        $versionDirs = Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notin @('Installer', 'Shared') } |
            Sort-Object Name -Descending
        foreach ($versionDir in $versionDirs) {
            $editions = Get-ChildItem -LiteralPath $versionDir.FullName -Directory -ErrorAction SilentlyContinue |
                Sort-Object {
                    $idx = $editionPriority.IndexOf($_.Name)
                    if ($idx -lt 0) { $editionPriority.Count } else { $idx }
                }
            foreach ($editionDir in $editions) {
                $candidate = Join-Path $editionDir.FullName 'VC\Auxiliary\Build\vcvarsall.bat'
                if (Test-Path -LiteralPath $candidate) {
                    $vcvarsallPath = $candidate
                    break
                }
            }
            if ($vcvarsallPath) { break }
        }
        if ($vcvarsallPath) { break }
    }

    if (-not $vcvarsallPath) {
        return $false
    }

    $hostArch = if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq [System.Runtime.InteropServices.Architecture]::Arm64) {
        'arm64'
    }
    else {
        'amd64'
    }
    $targetArch = if ($isArm64Target) { 'arm64' } elseif ($isX86Target) { 'x86' } else { 'amd64' }
    $vcEnv = if ($hostArch -eq $targetArch) { $targetArch } else { "${hostArch}_${targetArch}" }

    Write-Host "vswhere.exe did not locate VC++ tools; initializing MSVC environment ($vcEnv) from $vcvarsallPath..." -ForegroundColor Yellow
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = 'cmd.exe'
    $psi.Arguments = "/d /s /c `"call `"$vcvarsallPath`" $vcEnv >NUL && set`""
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $proc = [System.Diagnostics.Process]::Start($psi)
    $stdout = $proc.StandardOutput.ReadToEnd()
    $stderr = $proc.StandardError.ReadToEnd()
    $proc.WaitForExit()
    if ($proc.ExitCode -ne 0) {
        throw "Failed to initialize MSVC environment via $vcvarsallPath ($vcEnv): $stderr"
    }

    foreach ($line in ($stdout -split "`r?`n")) {
        $eqIndex = $line.IndexOf('=')
        if ($eqIndex -gt 0) {
            $name = $line.Substring(0, $eqIndex)
            $value = $line.Substring($eqIndex + 1)
            [System.Environment]::SetEnvironmentVariable($name, $value, 'Process')
        }
    }

    return $true
}

$useEnvironmentalTools = Initialize-NativeAotVcTools -TargetRuntime $Runtime

foreach ($key in $targets) {
    $projectName = $projectMap[$key]
    $csprojPath = Join-Path $repoRoot (Join-Path 'Apps' (Join-Path $projectName "$projectName.csproj"))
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
    if ($useEnvironmentalTools) {
        $publishArgs += '-p:IlcUseEnvironmentalTools=true'
    }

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

    $displayOutput = if ($publishDir.StartsWith($repoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        $publishDir.Substring($repoRoot.Length).TrimStart('\', '/')
    }
    else {
        $publishDir
    }

    $exeSizeMb = [math]::Round((Get-Item -LiteralPath $exePath).Length / 1MB, 2)
    $claySizeDisplay = if (Test-Path -LiteralPath $clayDllPath) {
        [math]::Round((Get-Item -LiteralPath $clayDllPath).Length / 1MB, 2)
    }
    else {
        'Embedded'
    }
    $results.Add([pscustomobject]@{
        Project = $projectName
        ExeMB   = $exeSizeMb
        ClayMB  = $claySizeDisplay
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
