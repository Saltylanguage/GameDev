[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceSand,
    [Parameter(Mandatory)][string]$OutputDirectory
)

# Build transparent shore overlays from the accepted Grass shared-vertex shapes.
# The sand material comes from the historical Desert_Full source texture.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$project = Split-Path -Parent $PSScriptRoot
$tileRoot = Join-Path $project 'Assets/Art/Terrain/Blob/64'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$candidate = Join-Path $output 'Shore'
New-Item -ItemType Directory -Path $candidate -Force | Out-Null
$masks = @(0,1,4,5,7,16,17,20,21,23,28,29,31,64,65,68,69,71,80,81,84,85,87,92,93,95,112,113,116,117,119,124,125,127,193,197,199,209,213,215,221,223,241,245,247,253,255)
$source = [Drawing.Bitmap]::new((Resolve-Path -LiteralPath $SourceSand).Path)
try {
    if ($source.Width -lt 64 -or $source.Height -lt 64) { throw 'Sand source must be at least 64 pixels square.' }
    $sand = [Drawing.Color[]]::new(4096)
    function Get-SourceSand([int]$x, [int]$y) {
        # Sample the interior of the source, leaving its old outline behind.
        $sx = [int][Math]::Floor(4 + $x * ($source.Width - 9) / 63.0)
        $sy = [int][Math]::Floor(4 + $y * ($source.Height - 9) / 63.0)
        $pixel = $source.GetPixel($sx, $sy)
        # Keep the recovered grain while lowering the yellow saturation.
        return [Drawing.Color]::FromArgb(255, [Math]::Max(0, $pixel.R - 18),
            [Math]::Max(0, $pixel.G - 15), [Math]::Min(255, $pixel.B + 22))
    }
    function Mix-Color([Drawing.Color]$a, [Drawing.Color]$b, [double]$weight) {
        return [Drawing.Color]::FromArgb(255,
            [int][Math]::Round($a.R * (1 - $weight) + $b.R * $weight),
            [int][Math]::Round($a.G * (1 - $weight) + $b.G * $weight),
            [int][Math]::Round($a.B * (1 - $weight) + $b.B * $weight))
    }
    for ($y = 0; $y -lt 64; $y++) {
        for ($x = 0; $x -lt 64; $x++) {
            $color = Get-SourceSand $x $y
            if ($x -lt 4 -or $x -gt 59) {
                $distance = [Math]::Min($x, 63 - $x)
                $color = Mix-Color $color (Get-SourceSand (63 - $x) $y) (0.5 * (4 - $distance) / 4)
            }
            if ($y -lt 4 -or $y -gt 59) {
                $distance = [Math]::Min($y, 63 - $y)
                $color = Mix-Color $color (Get-SourceSand $x (63 - $y)) (0.5 * (4 - $distance) / 4)
            }
            $sand[$x + $y * 64] = $color
        }
    }
    foreach ($mask in $masks) {
        $grassPath = Join-Path $tileRoot ('Grass/Grass_{0:D3}.png' -f $mask)
        $grass = [Drawing.Bitmap]::new($grassPath)
        $tile = [Drawing.Bitmap]::new(64, 64, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            for ($y = 0; $y -lt 64; $y++) {
                for ($x = 0; $x -lt 64; $x++) {
                    $pixel = $grass.GetPixel($x, $y)
                    $key = '{0},{1},{2}' -f $pixel.R, $pixel.G, $pixel.B
                    if ($key -in @('197,211,112', '132,163,64', '252,238,192')) {
                        $color = $sand[$x + $y * 64]
                        if ($key -eq '132,163,64') {
                            $color = [Drawing.Color]::FromArgb(255, [Math]::Max(0, $color.R - 16), [Math]::Max(0, $color.G - 16), [Math]::Max(0, $color.B - 12))
                        } elseif ($key -eq '252,238,192') {
                            $color = [Drawing.Color]::FromArgb(255, [Math]::Min(255, $color.R + 8), [Math]::Min(255, $color.G + 8), [Math]::Min(255, $color.B + 8))
                        }
                        $tile.SetPixel($x, $y, $color)
                    } elseif ($key -notin @('212,163,115', '200,146,94', '221,184,146', '231,204,177')) {
                        throw "Unexpected Grass palette color $key in $grassPath."
                    }
                }
            }
            $tile.Save((Join-Path $candidate ('Shore_{0:D3}.png' -f $mask)), [Drawing.Imaging.ImageFormat]::Png)
        } finally { $tile.Dispose(); $grass.Dispose() }
    }
} finally { $source.Dispose() }

function Get-VertexMask([string[]]$rows, [int]$x, [int]$y, [char]$family) {
    $height = $rows.Length
    $width = $rows[0].Length
    function Test-Cell([int]$cx, [int]$cy) {
        $cx = [Math]::Max(0, [Math]::Min($width - 1, $cx))
        $cy = [Math]::Max(0, [Math]::Min($height - 1, $cy))
        $cell = $rows[$height - 1 - $cy][$cx]
        return $cell -eq $family -or ($family -eq 'G' -and $cell -eq 'S')
    }
    $mask = 0
    if (Test-Cell ($x - 1) $y) { $mask = $mask -bor 128 -bor 64 -bor 1 }
    if (Test-Cell $x $y) { $mask = $mask -bor 2 -bor 1 -bor 4 }
    if (Test-Cell $x ($y - 1)) { $mask = $mask -bor 8 -bor 4 -bor 16 }
    if (Test-Cell ($x - 1) ($y - 1)) { $mask = $mask -bor 32 -bor 16 -bor 64 }
    return $mask
}

function Write-Preview([string[]]$rows, [string]$name, [int]$shoreWidth = 1) {
    $width = $rows[0].Length
    $height = $rows.Length
    # Match the simulation's edge-facing inland band and clipped ocean corners.
    $cells = @(foreach ($row in $rows) { ,($row.Replace('S', 'G').ToCharArray()) })
    for ($y = 0; $y -lt $height; $y++) {
        for ($x = 0; $x -lt $width; $x++) {
            if ($cells[$y][$x] -eq 'W') { continue }
            for ($dy = -$shoreWidth; $dy -le $shoreWidth; $dy++) {
                for ($dx = -$shoreWidth; $dx -le $shoreWidth; $dx++) {
                    $distanceX = [Math]::Abs($dx); $distanceY = [Math]::Abs($dy)
                    if ($shoreWidth -eq 1 -and $distanceX + $distanceY -gt 1) { continue }
                    if ($shoreWidth -eq 2 -and $distanceX -eq 2 -and $distanceY -eq 2) { continue }
                    $nx = $x + $dx; $ny = $y + $dy
                    if ($nx -ge 0 -and $nx -lt $width -and $ny -ge 0 -and $ny -lt $height -and $cells[$ny][$nx] -eq 'W') {
                        $cells[$y][$x] = 'S'
                    }
                }
            }
        }
    }
    $rows = @($cells | ForEach-Object { -join $_ })
    $bitmap = [Drawing.Bitmap]::new($width * 64, $height * 64, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceOver
    try {
        $graphics.Clear([Drawing.Color]::FromArgb(212, 163, 115))
        foreach ($family in @('Grass', 'Shore', 'Water')) {
            $character = switch ($family) { 'Grass' { 'G' } 'Shore' { 'S' } 'Water' { 'W' } }
            for ($y = 0; $y -le $height; $y++) {
                for ($x = 0; $x -le $width; $x++) {
                    $mask = Get-VertexMask $rows $x $y $character
                    if ($family -ne 'Grass' -and $mask -eq 0) { continue }
                    $folder = if ($family -eq 'Shore') { $candidate } else { Join-Path $tileRoot $family }
                    $path = Join-Path $folder ('{0}_{1:D3}.png' -f $family, $mask)
                    $tile = [Drawing.Bitmap]::new($path)
                    try { $graphics.DrawImageUnscaled($tile, $x * 64 - 32, ($height - $y) * 64 - 32) }
                    finally { $tile.Dispose() }
                }
            }
        }
        $bitmap.Save((Join-Path $output "$name.png"), [Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose(); $bitmap.Dispose() }
}

Write-Preview @(
    'GGGGGGGGGGGG', 'GGGGGGGGSSGG', 'GGGGGSSSWWGG', 'GGGSSWWWWWSS',
    'GSSWWWWWWWSS', 'GGSSWWWWSSGG', 'GGGGSSSSGGGG', 'GGGGGGGGGGGG'
) 'shore-river-preview'
Write-Preview @(
    'GGGGGGGGGGGG', 'GGGGSSSSGGGG', 'GGGSSWWSSGGG', 'GGSSWWWWSSGG',
    'GGSSWWWWSSGG', 'GGGSSWWSSGGG', 'GGGGSSSSGGGG', 'GGGGGGGGGGGG'
) 'shore-pond-preview'
Write-Preview @(
    'WWWWWWWWWWWWWW', 'WWWWGGGGGGWWWW', 'WWWGGGGGGGGWWW', 'WWGGGGGGGGGGWW',
    'WGGGGGGGGGGGGW', 'WGGGGGGGGGGGGW', 'WWGGGGGGGGGGWW', 'WWWGGGGGGGGWWW',
    'WWWWGGGGGGWWWW', 'WWWWWWWWWWWWWW'
) 'shore-ocean-preview' 2
Write-Output "Created 47 candidate shore tiles and previews in $output"
