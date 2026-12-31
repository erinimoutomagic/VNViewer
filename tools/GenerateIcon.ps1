param(
    [string]$Output = (Join-Path $PSScriptRoot '..\src\SentenceFlow\Assets\app.ico')
)

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Min($r * 2, [Math]::Min($w, $h))
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconPng([int]$size) {
    $render = $size * 4
    $bmp = New-Object System.Drawing.Bitmap($render, $render, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    # Black rounded tile, the same silhouette at every size.
    $pad = $render * 0.045
    $rect = New-Object System.Drawing.RectangleF($pad, $pad, ($render - 2 * $pad), ($render - 2 * $pad))
    $path = New-RoundedPath $rect.X $rect.Y $rect.Width $rect.Height ($render * 0.225)
    $ink = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 0, 0, 0))
    $g.FillPath($ink, $path)

    # Bold white "VNV", scaled to sit comfortably inside the tile.
    $family = New-Object System.Drawing.FontFamily('Segoe UI')
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = [System.Drawing.StringAlignment]::Center
    $fmt.LineAlignment = [System.Drawing.StringAlignment]::Center
    $fmt.FormatFlags = [System.Drawing.StringFormatFlags]::NoWrap
    $em = [float]($render * 0.40)
    $probe = New-Object System.Drawing.Drawing2D.GraphicsPath
    $probe.AddString('VNV', $family, [int][System.Drawing.FontStyle]::Bold, $em, (New-Object System.Drawing.PointF(0, 0)), $fmt)
    $pb = $probe.GetBounds()
    $probe.Dispose()
    $scale = [Math]::Min(($render * 0.74) / $pb.Width, ($render * 0.44) / $pb.Height)
    $em = [float]($em * $scale)

    $glyphs = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glyphs.AddString('VNV', $family, [int][System.Drawing.FontStyle]::Bold, $em, (New-Object System.Drawing.PointF(0, 0)), $fmt)
    $gb = $glyphs.GetBounds()
    $dx = [float](($render - $gb.Width) / 2 - $gb.X)
    $dy = [float](($render - $gb.Height) / 2 - $gb.Y)
    $move = New-Object System.Drawing.Drawing2D.Matrix
    $move.Translate($dx, $dy)
    $glyphs.Transform($move)
    $move.Dispose()

    $paper = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
    $g.FillPath($paper, $glyphs)
    $glyphs.Dispose()
    $paper.Dispose()
    $ink.Dispose()
    $path.Dispose()

    $g.Dispose()
    $out = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g2 = [System.Drawing.Graphics]::FromImage($out)
    $g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g2.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g2.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g2.DrawImage($bmp, 0, 0, $size, $size)
    $g2.Dispose()
    $bmp.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $out.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $out.Dispose()
    return $ms.ToArray()
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()
foreach ($s in $sizes) { $frames += ,@($s, (New-IconPng $s)) }

$dir = Split-Path -Parent $Output
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }

$fs = [System.IO.File]::Create($Output)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $s = $f[0]; $data = $f[1]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$dim)
    $bw.Write([byte]$dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($f in $frames) { $bw.Write([byte[]]$f[1]) }
$bw.Dispose()
Write-Output "Wrote $Output ($((Get-Item $Output).Length) bytes)"
