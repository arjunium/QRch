# Generates a PNG-in-ICO app icon for QRch (no external dependencies).
param(
    [string]$Output = (Join-Path $PSScriptRoot '..\QRch\Assets\app.ico')
)

Add-Type -AssemblyName System.Drawing

function New-QRIconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [int][Math]::Round($size * 0.04)
    $rect = [System.Drawing.Rectangle]::new($pad, $pad, ($size - 2 * $pad), ($size - 2 * $pad))
    $radius = [int][Math]::Round($size * 0.22)

    # Rounded indigo tile
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc(($rect.Right - $d), $rect.Y, $d, $d, 270, 90)
    $path.AddArc(($rect.Right - $d), ($rect.Bottom - $d), $d, $d, 0, 90)
    $path.AddArc($rect.X, ($rect.Bottom - $d), $d, $d, 90, 90)
    $path.CloseFigure()

    $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 99, 102, 241),
        [System.Drawing.Color]::FromArgb(255, 67, 56, 202),
        45)
    $g.FillPath($brush, $path)
    $brush.Dispose()

    # White QR glyph in a 7x7 module grid
    $grid = @(
        '1110111',
        '1010011',
        '1110110',
        '0001001',
        '1101101',
        '1010010',
        '1111101'
    )
    $u = $size / 16.0
    $x0 = $size * 0.16
    $y0 = $size * 0.16
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    for ($r = 0; $r -lt 7; $r++) {
        for ($c = 0; $c -lt 7; $c++) {
            if ($grid[$r][$c] -eq '1') {
                $x = [int][Math]::Round($x0 + $c * $u)
                $y = [int][Math]::Round($y0 + $r * $u)
                $s = [int][Math]::Ceiling($u)
                $g.FillRectangle($white, $x, $y, $s, $s)
            }
        }
    }
    $white.Dispose()
    $path.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose()
    $bmp.Dispose()
    return ,$ms.ToArray()
}

# ICO with 16, 32, 48, 256 PNG-compressed entries (Windows Vista+)
$sizes = @(16, 32, 48, 256)
$images = @{}
foreach ($s in $sizes) { $images[$s] = New-QRIconPng $s }

$out = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($out)
$writer.Write([UInt16]0)          # reserved
$writer.Write([UInt16]1)          # type = icon
$writer.Write([UInt16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
foreach ($s in $sizes) {
    [byte[]]$bytes = $images[$s]
    $writer.Write([byte]($s -band 0xFF))  # width (0 = 256)
    $writer.Write([byte]($s -band 0xFF))  # height
    $writer.Write([byte]0)                # color count
    $writer.Write([byte]0)                # reserved
    $writer.Write([UInt16]1)              # planes
    $writer.Write([UInt16]32)             # bits per pixel
    $writer.Write([UInt32]$bytes.Length)
    $writer.Write([UInt32]$offset)
    $offset += $bytes.Length
}
foreach ($s in $sizes) {
    $writer.Write([byte[]]$images[$s])
}
$writer.Flush()

$fullPath = [System.IO.Path]::GetFullPath($Output)
New-Item -ItemType Directory -Force -Path (Split-Path $fullPath) | Out-Null
[System.IO.File]::WriteAllBytes($fullPath, $out.ToArray())
$writer.Dispose()
$out.Dispose()
"Wrote $fullPath ($((Get-Item $fullPath).Length) bytes)"
