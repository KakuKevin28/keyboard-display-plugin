# Builds a multi-resolution PNG-compressed ICO (16, 24, 32, 48, 256) for the app.
# Keep this file ASCII-only: Windows PowerShell 5.1 mis-parses UTF-8 without BOM.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$outPath = Join-Path $root 'src\KeyDisplay.ico'

function New-RoundRect([System.Drawing.RectangleF]$rect, [float]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Min($radius * 2, [Math]::Min($rect.Width, $rect.Height))
    if ($d -le 1) {
        $path.AddRectangle($rect)
        return $path
    }
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconPng([int]$size) {
    $s = [float]$size / 256.0
    $bmp = $null
    $g = $null
    $outer = $null
    $bgBrush = $null
    $borderPen = $null
    $cap = $null
    $capBrush = $null
    $capPen = $null
    $font = $null
    $textBrush = $null
    $format = $null
    $barPen = $null
    $ms = $null

    try {
        $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)

        $outer = New-RoundRect ([System.Drawing.RectangleF]::new(8 * $s, 8 * $s, 240 * $s, 240 * $s)) (52 * $s)
        $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 28, 31, 40))
        $g.FillPath($bgBrush, $outer)
        $borderWidth = [Math]::Max(1.0, 8.0 * $s)
        $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 96, 126, 190), [float]$borderWidth)
        $g.DrawPath($borderPen, $outer)

        $cap = New-RoundRect ([System.Drawing.RectangleF]::new(58 * $s, 52 * $s, 140 * $s, 140 * $s)) (26 * $s)
        $capBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 244, 247, 252))
        $g.FillPath($capBrush, $cap)
        $capWidth = [Math]::Max(1.0, 6.0 * $s)
        $capPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 210, 218, 232), [float]$capWidth)
        $g.DrawPath($capPen, $cap)

        $fontSize = [Math]::Max(7.0, 86.0 * $s)
        $font = New-Object System.Drawing.Font('Segoe UI', [float]$fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        $textBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 28, 31, 40))
        $format = New-Object System.Drawing.StringFormat
        $format.Alignment = [System.Drawing.StringAlignment]::Center
        $format.LineAlignment = [System.Drawing.StringAlignment]::Center
        $g.DrawString('K', $font, $textBrush, [System.Drawing.RectangleF]::new(58 * $s, 46 * $s, 140 * $s, 150 * $s), $format)

        # A short bar under the keycap hints at a keyboard row.
        $barWidth = [Math]::Max(1.0, 10.0 * $s)
        $barPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 96, 126, 190), [float]$barWidth)
        $g.DrawLine($barPen, [float](92 * $s), [float](212 * $s), [float](164 * $s), [float](212 * $s))

        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        return $ms.ToArray()
    }
    finally {
        if ($ms -ne $null) { $ms.Dispose() }
        if ($barPen -ne $null) { $barPen.Dispose() }
        if ($format -ne $null) { $format.Dispose() }
        if ($textBrush -ne $null) { $textBrush.Dispose() }
        if ($font -ne $null) { $font.Dispose() }
        if ($capPen -ne $null) { $capPen.Dispose() }
        if ($capBrush -ne $null) { $capBrush.Dispose() }
        if ($cap -ne $null) { $cap.Dispose() }
        if ($borderPen -ne $null) { $borderPen.Dispose() }
        if ($bgBrush -ne $null) { $bgBrush.Dispose() }
        if ($outer -ne $null) { $outer.Dispose() }
        if ($g -ne $null) { $g.Dispose() }
        if ($bmp -ne $null) { $bmp.Dispose() }
    }
}

$sizes = @(16, 24, 32, 48, 256)
$entries = @()
foreach ($sz in $sizes) {
    $pngBytes = New-IconPng $sz
    $entries += [PSCustomObject]@{
        Size = $sz
        Data = $pngBytes
    }
}

# ICO container: ICONDIR(6) + ICONDIRENTRY(16 * count) + concatenated PNG payloads.
$ico = $null
$writer = $null
try {
    $ico = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter($ico)
    $writer.Write([UInt16]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]$entries.Count)

    $offset = [UInt32](6 + 16 * $entries.Count)
    foreach ($entry in $entries) {
        $dim = [byte]0
        if ($entry.Size -lt 256) {
            $dim = [byte]$entry.Size
        }
        $writer.Write($dim)
        $writer.Write($dim)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]32)
        $writer.Write([UInt32]$entry.Data.Length)
        $writer.Write($offset)
        $offset = [UInt32]($offset + $entry.Data.Length)
    }

    foreach ($entry in $entries) {
        $writer.Write($entry.Data)
    }

    $writer.Flush()
    [System.IO.File]::WriteAllBytes($outPath, $ico.ToArray())
}
finally {
    if ($writer -ne $null) { $writer.Dispose() }
    if ($ico -ne $null) { $ico.Dispose() }
}

Write-Host "Multi-size icon written to $outPath"