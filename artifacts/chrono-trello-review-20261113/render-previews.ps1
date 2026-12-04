Add-Type -AssemblyName PresentationCore

$sourceRoot = 'C:\Users\joshc\AppData\Local\Packages\openai.codex_2p2nqsd0c76g0\AC\#!sandbox.{1f656aab-3abb-4e16-9832-9d3120150a6c}\Temp\browser-use\assets'
$outputRoot = Split-Path -Parent $PSCommandPath

function Write-PreviewSheet($folder, $fileName, $title, $columns, $scale) {
    $manifest = Get-Content -LiteralPath (Join-Path (Join-Path $sourceRoot $folder) 'manifest.json') -Raw | ConvertFrom-Json
    $assets = @($manifest.assets | Sort-Object {
        if ($_.name -match '_(\d+)\.webp$') { return [int]$Matches[1] }
        return $_.name
    })
    if ($fileName -eq 'hero.png') { $assets = @($assets | Where-Object { $_.name -eq 'Hero_Image.webp' } | Select-Object -First 1) }
    $cellWidth = 164
    $cellHeight = 166
    $header = 48
    $rows = [int][Math]::Ceiling($assets.Count / $columns)
    $width = $columns * $cellWidth
    $height = $header + $rows * $cellHeight
    $visual = [System.Windows.Media.DrawingVisual]::new()
    [System.Windows.Media.RenderOptions]::SetBitmapScalingMode($visual, [System.Windows.Media.BitmapScalingMode]::NearestNeighbor)
    $context = $visual.RenderOpen()
    $context.DrawRectangle([System.Windows.Media.Brushes]::White, $null, [System.Windows.Rect]::new(0, 0, $width, $height))
    $font = [System.Windows.Media.Typeface]::new('Segoe UI')
    $heading = [System.Windows.Media.FormattedText]::new($title, [Globalization.CultureInfo]::InvariantCulture, [System.Windows.FlowDirection]::LeftToRight, $font, 20, [System.Windows.Media.Brushes]::Black, 1.0)
    $context.DrawText($heading, [System.Windows.Point]::new(12, 10))
    for ($i = 0; $i -lt $assets.Count; $i++) {
        $asset = $assets[$i]
        $column = $i % $columns
        $row = [int][Math]::Floor($i / $columns)
        $x = $column * $cellWidth + 8
        $y = $header + $row * $cellHeight + 8
        $context.DrawRectangle([System.Windows.Media.Brushes]::Beige, $null, [System.Windows.Rect]::new($x, $y, 148, 150))
        $decoder = [System.Windows.Media.Imaging.BitmapDecoder]::Create([Uri]$asset.path, [System.Windows.Media.Imaging.BitmapCreateOptions]::None, [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $frame = $decoder.Frames[0]
        $size = [Math]::Min(128, [Math]::Min($frame.PixelWidth, $frame.PixelHeight) * $scale)
        $context.DrawImage($frame, [System.Windows.Rect]::new($x + (148 - $size) / 2, $y + 4, $size, $size))
        $label = [System.IO.Path]::GetFileNameWithoutExtension($asset.name)
        $caption = [System.Windows.Media.FormattedText]::new($label, [Globalization.CultureInfo]::InvariantCulture, [System.Windows.FlowDirection]::LeftToRight, $font, 11, [System.Windows.Media.Brushes]::Black, 1.0)
        $context.DrawText($caption, [System.Windows.Point]::new($x + 5, $y + 132))
    }
    $context.Close()
    $bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($width, $height, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [System.IO.File]::Create((Join-Path $outputRoot $fileName))
    try { $encoder.Save($stream) } finally { $stream.Dispose() }
}

Write-PreviewSheet '0beba5bd-1e02-451b-adba-ded5f344212c' 'desert.png' 'Desert tiles on Trello - 15' 5 2
Write-PreviewSheet 'b826728e-8981-433b-9f2e-3801d26a44a1' 'ui-icons.png' 'UI icons on Trello - 12' 4 2
Write-PreviewSheet '4d71d398-e07d-42cb-a008-bc3220fac86d' 'animals.png' 'Animal faces on Trello - 5' 5 2
Write-PreviewSheet '1fd225c6-5485-4cd7-8e26-185c6f0a43ae' 'grass.png' 'Grass source tiles on Trello - 15' 5 2
