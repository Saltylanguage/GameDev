[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$UnityPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [switch]$AllowDirty
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$unity = (Resolve-Path -LiteralPath $UnityPath).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Output directory already exists. Choose a new directory." }
foreach ($folder in 'Assets','Packages','ProjectSettings') {
    $sourceDirectory = [IO.Path]::GetFullPath((Join-Path $project $folder)).TrimEnd('\')
    if ($output.TrimEnd('\').Equals($sourceDirectory, [StringComparison]::OrdinalIgnoreCase) -or
        $output.StartsWith($sourceDirectory + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Output must be outside Unity source directories."
    }
}
$expected = ((Get-Content -LiteralPath (Join-Path $project 'ProjectSettings/ProjectVersion.txt') |
    Where-Object { $_ -match '^m_EditorVersion:\s+' }) -replace '^m_EditorVersion:\s+','').Trim()
$actual = (Get-Item -LiteralPath $unity).VersionInfo.ProductVersion.Split('_')[0]
if ($actual -ne $expected) { throw "Unity version $actual does not match project version $expected." }

$revision = (& git -C $project rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not read the source revision.' }
$changes = @(& git -C $project status --porcelain --untracked-files=all -- Assets Packages ProjectSettings tools/Build-WindowsRelease.ps1 docs/WindowsPlaytestGuide.md)
if ($LASTEXITCODE -ne 0) { throw 'Could not check the source state.' }
$dirty = $changes.Count -gt 0
if ($dirty -and !$AllowDirty) { throw 'Release source is dirty. Commit the intended changes or use -AllowDirty for a local test build.' }

New-Item -ItemType Directory -Path $output | Out-Null
$previousOutput = $env:SALTY_RELEASE_OUTPUT
$previousRevision = $env:SALTY_RELEASE_REVISION
$previousDirty = $env:SALTY_RELEASE_DIRTY
try {
    $env:SALTY_RELEASE_OUTPUT = $output
    $env:SALTY_RELEASE_REVISION = $revision
    $env:SALTY_RELEASE_DIRTY = $dirty.ToString().ToLowerInvariant()
    $log = Join-Path $output 'editor-build.log'
    $process = Start-Process -FilePath $unity -WindowStyle Hidden -ArgumentList @(
        '-batchmode','-nographics','-quit','-buildTarget','Win64',
        '-projectPath',('"'+$project+'"'),
        '-executeMethod','SaltyGame.EditorTools.WindowsReleaseBuild.Build',
        '-logFile',('"'+$log+'"')
    ) -PassThru
    $null = $process.Handle
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Unity exited with code $($process.ExitCode). See $log." }
    $resultPath = Join-Path $output 'build-result.json'
    if (!(Test-Path -LiteralPath $resultPath)) { throw "Unity did not write a build result. See $log." }
    $result = Get-Content -Raw -LiteralPath $resultPath | ConvertFrom-Json
    if ($result.result -ne 'Succeeded') { throw "Build result was $($result.result). See $log." }
    $player = Join-Path $output 'player'
    $supportFiles = @(Get-ChildItem -LiteralPath $player -Directory -Filter '*_DoNotShip')
    if ($supportFiles.Count -gt 0) {
        $supportDirectory = Join-Path $output 'build-support'
        New-Item -ItemType Directory -Path $supportDirectory | Out-Null
        foreach ($support in $supportFiles) {
            Move-Item -LiteralPath $support.FullName -Destination $supportDirectory
        }
    }
    Copy-Item -LiteralPath (Join-Path $project 'docs/WindowsPlaytestGuide.md') -Destination (Join-Path $output 'README-PLAYTEST.md')
    Compress-Archive -LiteralPath @(
        $player,
        (Join-Path $output 'build-identity.json'),
        $resultPath,
        (Join-Path $output 'README-PLAYTEST.md')
    ) -DestinationPath (Join-Path $output 'GalapagOS-Windows.zip')
    Write-Output "Windows build and playtest package written to $output"
} finally {
    $env:SALTY_RELEASE_OUTPUT = $previousOutput
    $env:SALTY_RELEASE_REVISION = $previousRevision
    $env:SALTY_RELEASE_DIRTY = $previousDirty
}
