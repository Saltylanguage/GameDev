[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory
)

# Add sparse, short highlights just inside the existing water silhouette.
# Leave the outer four pixels untouched so compatible tile edges still match.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if ($source -eq $output) { throw 'Choose a separate output directory.' }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$masks = @(7,28,31,112,119,124,127,193,199,221,223,241,247,253,255)
$changed = 0
foreach ($mask in $masks) {
    $name = 'Water_{0:D3}.png' -f $mask
    if ($mask -eq 255) {
        # The fully covered tile has no edge to decorate.
        Copy-Item -LiteralPath (Join-Path $source $name) -Destination (Join-Path $output $name) -Force
        continue
    }
    $image = [Drawing.Bitmap]::new((Join-Path $source $name))
    $tile = [Drawing.Bitmap]::new(64, 64, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        if ($image.Width -ne 64 -or $image.Height -ne 64) { throw "$name must be 64 by 64 pixels." }
        for ($y = 0; $y -lt 64; $y++) {
            for ($x = 0; $x -lt 64; $x++) {
                $pixel = $image.GetPixel($x, $y)
                $color = $pixel
                $phase = ($x + 7 * [int][Math]::Floor($y / 4.0) + $mask * 3) % 19
                if ($pixel.A -gt 0 -and $x -ge 4 -and $x -lt 60 -and $y -ge 4 -and $y -lt 60 -and
                    $y % 4 -eq 0 -and $phase -lt (5 + $mask % 4)) {
                    $distance = 10
                    for ($dy = -3; $dy -le 3; $dy++) {
                        for ($dx = -3; $dx -le 3; $dx++) {
                            $squared = $dx * $dx + $dy * $dy
                            if ($squared -lt $distance -and $image.GetPixel($x + $dx, $y + $dy).A -eq 0) {
                                $distance = $squared
                            }
                        }
                    }
                    if ($distance -lt 10) {
                        $weight = if ($distance -le 1) { 0.55 } else { 0.35 }
                        $color = [Drawing.Color]::FromArgb($pixel.A,
                            [int][Math]::Round($pixel.R * (1 - $weight) + 89 * $weight),
                            [int][Math]::Round($pixel.G * (1 - $weight) + 165 * $weight),
                            [int][Math]::Round($pixel.B * (1 - $weight) + 167 * $weight))
                        $changed++
                    }
                }
                $tile.SetPixel($x, $y, $color)
            }
        }
        $tile.Save((Join-Path $output $name), [Drawing.Imaging.ImageFormat]::Png)
    } finally { $tile.Dispose(); $image.Dispose() }
}
Write-Output "Created $($masks.Count) water tiles with $changed edge highlight pixels in $output"
