# Builds a single 256x256 PNG-compressed ICO for the app.
# Keep this file ASCII-only: Windows PowerShell 5.1 mis-parses UTF-8 without BOM.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$outPath = Join-Path $root 'src\KeyDisplay.ico'

function New-RoundRect([System.Drawing.RectangleF]$rect, [float]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

$size = 256
$bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

$outer = New-RoundRect ([System.Drawing.RectangleF]::new(8, 8, 240, 240)) 52
$bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 28, 31, 40))
$g.FillPath($bgBrush, $outer)
$borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 96, 126, 190), 8)
$g.DrawPath($borderPen, $outer)

$cap = New-RoundRect ([System.Drawing.RectangleF]::new(58, 52, 140, 140)) 26
$capBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 244, 247, 252))
$g.FillPath($capBrush, $cap)
$capPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 210, 218, 232), 6)
$g.DrawPath($capPen, $cap)

$font = New-Object System.Drawing.Font('Segoe UI', 86, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$textBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 28, 31, 40))
$format = New-Object System.Drawing.StringFormat
$format.Alignment = [System.Drawing.StringAlignment]::Center
$format.LineAlignment = [System.Drawing.StringAlignment]::Center
$g.DrawString('K', $font, $textBrush, [System.Drawing.RectangleF]::new(58, 46, 140, 150), $format)

# A short bar under the keycap hints at a keyboard row.
$barPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 96, 126, 190), 10)
$g.DrawLine($barPen, 92, 212, 164, 212)

$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$png = $ms.ToArray()

# ICO container: ICONDIR(6) + ICONDIRENTRY(16) + PNG payload.
$ico = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($ico)
$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]1)
$writer.Write([byte]0)
$writer.Write([byte]0)
$writer.Write([byte]0)
$writer.Write([byte]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]32)
$writer.Write([UInt32]$png.Length)
$writer.Write([UInt32]22)
$writer.Write($png)
$writer.Flush()
[System.IO.File]::WriteAllBytes($outPath, $ico.ToArray())

$writer.Dispose(); $ico.Dispose(); $ms.Dispose()
$font.Dispose(); $g.Dispose(); $bmp.Dispose()
Write-Host "Icon written to $outPath"