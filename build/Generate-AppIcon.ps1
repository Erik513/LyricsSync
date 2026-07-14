$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$assetsDir = Join-Path $root "src\LyricsSync.WinForms\Assets"
New-Item -ItemType Directory -Path $assetsDir -Force | Out-Null

Add-Type -AssemblyName System.Drawing

function New-RoundedRectanglePath([System.Drawing.RectangleF]$rect, [float]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $diameter, $diameter, 180, 90)
    $path.AddArc($rect.Right - $diameter, $rect.Y, $diameter, $diameter, 270, 90)
    $path.AddArc($rect.Right - $diameter, $rect.Bottom - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-LogoBitmap([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)

    $outer = New-Object System.Drawing.RectangleF(($size * 0.055), ($size * 0.055), ($size * 0.89), ($size * 0.89))
    $radius = [float]($size * 0.20)
    $path = New-RoundedRectanglePath $outer $radius
    $tileBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 55, 224, 139))
    $graphics.FillPath($tileBrush, $path)
    $tileBrush.Dispose()
    $path.Dispose()

    $noteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 17, 22, 25))
    $graphics.FillRectangle(
        $noteBrush,
        [float]($size * 0.58),
        [float]($size * 0.20),
        [float]($size * 0.13),
        [float]($size * 0.48))
    $graphics.FillEllipse(
        $noteBrush,
        [float]($size * 0.32),
        [float]($size * 0.57),
        [float]($size * 0.39),
        [float]($size * 0.27))

    $flag = New-Object System.Drawing.Drawing2D.GraphicsPath
    $flag.AddBezier(
        [float]($size * 0.66), [float]($size * 0.20),
        [float]($size * 0.82), [float]($size * 0.23),
        [float]($size * 0.85), [float]($size * 0.36),
        [float]($size * 0.84), [float]($size * 0.45))
    $flag.AddBezier(
        [float]($size * 0.84), [float]($size * 0.45),
        [float]($size * 0.81), [float]($size * 0.36),
        [float]($size * 0.74), [float]($size * 0.34),
        [float]($size * 0.66), [float]($size * 0.33))
    $flag.CloseFigure()
    $graphics.FillPath($noteBrush, $flag)
    $flag.Dispose()
    $noteBrush.Dispose()

    $graphics.Dispose()
    return $bitmap
}

function Get-PngBytes([System.Drawing.Bitmap]$bitmap) {
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $stream.ToArray()
    $stream.Dispose()
    return $bytes
}

function Get-IcoImageBytes([System.Drawing.Bitmap]$bitmap) {
    $size = $bitmap.Width
    $pixelStride = $size * 4
    $pixelBytes = New-Object byte[] ($pixelStride * $size)

    for ($y = 0; $y -lt $size; $y++) {
        $targetY = $size - 1 - $y
        for ($x = 0; $x -lt $size; $x++) {
            $color = $bitmap.GetPixel($x, $y)
            $offset = ($targetY * $pixelStride) + ($x * 4)
            $pixelBytes[$offset] = $color.B
            $pixelBytes[$offset + 1] = $color.G
            $pixelBytes[$offset + 2] = $color.R
            $pixelBytes[$offset + 3] = $color.A
        }
    }

    $maskStride = [int]([Math]::Ceiling($size / 32.0) * 4)
    $maskBytes = New-Object byte[] ($maskStride * $size)

    $stream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter($stream)
    try {
        $writer.Write([UInt32]40)
        $writer.Write([Int32]$size)
        $writer.Write([Int32]($size * 2))
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]32)
        $writer.Write([UInt32]0)
        $writer.Write([UInt32]$pixelBytes.Length)
        $writer.Write([Int32]0)
        $writer.Write([Int32]0)
        $writer.Write([UInt32]0)
        $writer.Write([UInt32]0)
        $writer.Write($pixelBytes)
        $writer.Write($maskBytes)
        return $stream.ToArray()
    }
    finally {
        $writer.Dispose()
        $stream.Dispose()
    }
}

function Write-Ico([string]$path, [int[]]$sizes) {
    $entries = @()
    foreach ($size in $sizes) {
        $bitmap = New-LogoBitmap $size
        try {
            [byte[]]$imageBytes = Get-IcoImageBytes $bitmap
            $entries += [pscustomobject]@{
                Size = $size
                Bytes = $imageBytes
            }
        }
        finally {
            $bitmap.Dispose()
        }
    }

    $stream = [System.IO.File]::Create($path)
    $writer = New-Object System.IO.BinaryWriter($stream)
    try {
        $writer.Write([UInt16]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]$entries.Count)

        $offset = 6 + ($entries.Count * 16)
        foreach ($entry in $entries) {
            $iconSize = if ($entry.Size -ge 256) { 0 } else { $entry.Size }
            $writer.Write([byte]$iconSize)
            $writer.Write([byte]$iconSize)
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([UInt16]1)
            $writer.Write([UInt16]32)
            $writer.Write([UInt32]$entry.Bytes.Length)
            $writer.Write([UInt32]$offset)
            $offset += $entry.Bytes.Length
        }

        foreach ($entry in $entries) {
            $writer.Write($entry.Bytes)
        }
    }
    finally {
        $writer.Dispose()
        $stream.Dispose()
    }
}

$logoPng = Join-Path $assetsDir "LyricsSync-logo.png"
$iconPath = Join-Path $assetsDir "LyricsSync.ico"

$logo = New-LogoBitmap 512
try {
    $logo.Save($logoPng, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $logo.Dispose()
}

Write-Ico $iconPath @(16, 24, 32, 48, 64, 128, 256)
Write-Host "Generated $iconPath"
Write-Host "Generated $logoPng"
