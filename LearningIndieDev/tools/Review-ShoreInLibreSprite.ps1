[CmdletBinding(DefaultParameterSetName = 'Export')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Export')][switch]$Export,
    [Parameter(Mandatory, ParameterSetName = 'Export')][string]$TilesDirectory,
    [Parameter(Mandatory, ParameterSetName = 'Import')][switch]$Import,
    [Parameter(Mandatory, ParameterSetName = 'Import')][string]$Sheet,
    [Parameter(Mandatory, ParameterSetName = 'Import')][string]$Manifest,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$LibreSprite = 'libresprite.exe'
)

# Export a native editable sheet or split an edited sheet into candidate tiles.
# The import writes PNGs only. Unity's existing .meta files remain untouched.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$masks = @(0,1,4,5,7,16,17,20,21,23,28,29,31,64,65,68,69,71,80,81,84,85,87,92,93,95,112,113,116,117,119,124,125,127,193,197,199,209,213,215,221,223,241,245,247,253,255)
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
New-Item -ItemType Directory -Path $output -Force | Out-Null

function Invoke-LibreSpriteBatch([string[]]$Arguments, [string]$LogName) {
    $stdout = Join-Path $output ($LogName + '.stdout.txt')
    $stderr = Join-Path $output ($LogName + '.stderr.txt')
    $process = Start-Process -FilePath $LibreSprite -ArgumentList $Arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    if (-not $process.WaitForExit(60000)) {
        Stop-Process -Id $process.Id
        throw "LibreSprite timed out. See $stderr."
    }
    if ($process.ExitCode -ne 0) { throw "LibreSprite exited with $($process.ExitCode). See $stderr." }
}

function Quote-File([string]$Path) { return '"' + $Path + '"' }

if ($Export) {
    $tiles = (Resolve-Path -LiteralPath $TilesDirectory).Path
    $sheetPath = Join-Path $output 'Shore_64.png'
    $manifestPath = Join-Path $output 'Shore_64.json'
    $nativePath = Join-Path $output 'Shore_64.ase'
    foreach ($path in @($sheetPath, $manifestPath, $nativePath)) {
        if (Test-Path -LiteralPath $path) { throw "Output already exists: $path. Choose a fresh directory." }
    }
    # The suffix prevents LibreSprite from loading numbered PNGs as animation frames.
    $stage = Join-Path $output 'tiles'
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    $inputs = @()
    foreach ($mask in $masks) {
        $name = 'Shore_{0:D3}' -f $mask
        $source = Join-Path $tiles ($name + '.png')
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing tile: $source" }
        $staged = Join-Path $stage ($name + '-tile.png')
        Copy-Item -LiteralPath $source -Destination $staged -Force
        $inputs += Quote-File $staged
    }
    Invoke-LibreSpriteBatch (@('-b') + $inputs + @('--sheet-type','rows','--sheet-width','512','--sheet',(Quote-File $sheetPath),'--data',(Quote-File $manifestPath))) 'export'
    if (-not (Test-Path -LiteralPath $manifestPath) -or -not (Test-Path -LiteralPath $sheetPath)) { throw 'LibreSprite did not create the sheet and manifest.' }
    # Keep the manifest portable when the sheet is checked into the project.
    $manifestData = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $manifestData.meta.image = 'Shore_64.png'
    $manifestData | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $manifestPath -Encoding utf8
    Invoke-LibreSpriteBatch @('-b',(Quote-File $sheetPath),'--save-as',(Quote-File $nativePath)) 'convert'
    if (-not (Test-Path -LiteralPath $nativePath)) { throw 'LibreSprite did not create the native sheet.' }
    Write-Output "Editable sheet: $nativePath"
    Write-Output "Keep the matching manifest: $manifestPath"
    return
}

$inputSheet = (Resolve-Path -LiteralPath $Sheet).Path
if ([IO.Path]::GetExtension($inputSheet) -ine '.png') {
    $converted = Join-Path $output 'Shore_64.edited.png'
    if (Test-Path -LiteralPath $converted) { throw "Output already exists: $converted. Choose a fresh directory." }
    Invoke-LibreSpriteBatch @('-b',(Quote-File $inputSheet),'--save-as',(Quote-File $converted)) 'convert'
    $inputSheet = $converted
}
$data = Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json
$frames = @($data.frames.PSObject.Properties)
if ($frames.Count -ne $masks.Count) { throw 'The manifest must contain exactly 47 shore tiles.' }
$bitmap = [Drawing.Bitmap]::new($inputSheet)
try {
    if ($bitmap.Width -ne $data.meta.size.w -or $bitmap.Height -ne $data.meta.size.h) { throw 'The edited sheet must retain its original dimensions.' }
    $seen = @{}
    $rectangles = @()
    $jobs = @()
    foreach ($entry in $frames) {
        if ($entry.Name -notmatch '^Shore_(\d{3})-tile\.png$') { throw "Unexpected frame name: $($entry.Name)" }
        $mask = [int]$Matches[1]
        $frame = $entry.Value.frame
        if ($mask -notin $masks -or $seen.ContainsKey($mask) -or $entry.Value.rotated -or $entry.Value.trimmed -or
            $frame.w -ne 64 -or $frame.h -ne 64 -or $frame.x -lt 0 -or $frame.y -lt 0 -or
            $frame.x + 64 -gt $bitmap.Width -or $frame.y + 64 -gt $bitmap.Height) { throw "Invalid frame: $($entry.Name)" }
        foreach ($other in $rectangles) {
            if ([Math]::Abs($frame.x - $other.x) -lt 64 -and [Math]::Abs($frame.y - $other.y) -lt 64) { throw 'Manifest frames overlap.' }
        }
        $seen[$mask] = $true
        $rectangles += $frame
        $destination = Join-Path $output ('Shore_{0:D3}.png' -f $mask)
        if (Test-Path -LiteralPath $destination) { throw "Output already exists: $destination. Choose a fresh directory." }
        $jobs += @{ Frame = $frame; Destination = $destination }
    }
    foreach ($job in $jobs) {
        $tile = [Drawing.Bitmap]::new(64, 64, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            for ($y = 0; $y -lt 64; $y++) {
                for ($x = 0; $x -lt 64; $x++) {
                    $tile.SetPixel($x, $y, $bitmap.GetPixel($job.Frame.x + $x, $job.Frame.y + $y))
                }
            }
            $tile.Save($job.Destination, [Drawing.Imaging.ImageFormat]::Png)
        } finally { $tile.Dispose() }
    }
} finally { $bitmap.Dispose() }
Write-Output "Wrote $($jobs.Count) candidate tiles to $output"
