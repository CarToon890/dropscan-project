# Regenerates Assets/DropScan.ico from the logo geometry below (Windows PowerShell 5.1 or PowerShell 7 on Windows).
# Terracotta rounded square with a white drop built from QR-style square modules ("Pixel steps").
param([string]$OutDir = (Join-Path $PSScriptRoot '..\Assets'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$terracotta = [System.Drawing.Color]::FromArgb(255, 0xC6, 0x5D, 0x3B)
$white = [System.Drawing.Color]::White

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}

function Render([int]$size) {
    $scale = 8
    $big = $size * $scale
    $bmp = New-Object System.Drawing.Bitmap $big, $big, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform($big / 256.0, $big / 256.0)
    $bg = New-Object System.Drawing.SolidBrush $terracotta; $fg = New-Object System.Drawing.SolidBrush $white
    $g.FillPath($bg, (New-RoundedRect 16 16 224 224 56))
    # Drop built from QR-style modules on a 36 px grid (pointed tip, widest at the middle rows).
    $rows = @(@(40, @(112)), @(76, @(76, 112, 148)), @(112, @(40, 76, 112, 148, 184)), @(148, @(40, 76, 112, 148, 184)), @(184, @(76, 112, 148)))
    foreach ($row in $rows) { foreach ($x in $row[1]) { $g.FillPath($fg, (New-RoundedRect $x $row[0] 32 32 7)) } }
    $g.Dispose()
    $out = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g2 = [System.Drawing.Graphics]::FromImage($out)
    $g2.InterpolationMode = 'HighQualityBicubic'; $g2.PixelOffsetMode = 'HighQuality'; $g2.CompositingMode = 'SourceCopy'
    $g2.DrawImage($bmp, 0, 0, $size, $size); $g2.Dispose(); $bmp.Dispose()
    $out
}

function Get-PngBytes($bmp) { $ms = New-Object System.IO.MemoryStream; $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); ,$ms.ToArray() }

function Get-DibBytes($bmp) {
    $w = $bmp.Width; $h = $bmp.Height
    $data = $bmp.LockBits((New-Object System.Drawing.Rectangle 0, 0, $w, $h), 'ReadOnly', [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $pixels = New-Object byte[] ($w * $h * 4)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $pixels, 0, $pixels.Length); $bmp.UnlockBits($data)
    $ms = New-Object System.IO.MemoryStream; $bw = New-Object System.IO.BinaryWriter $ms
    $bw.Write([uint32]40); $bw.Write([int32]$w); $bw.Write([int32]($h * 2)); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]0); $bw.Write([uint32]($w * $h * 4)); $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([uint32]0); $bw.Write([uint32]0)
    for ($row = $h - 1; $row -ge 0; $row--) { $bw.Write($pixels, $row * $w * 4, $w * 4) }
    $maskStride = [int]([Math]::Ceiling($w / 32.0) * 4)
    $bw.Write((New-Object byte[] ($maskStride * $h)))
    $bw.Flush(); ,$ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$images = foreach ($s in $sizes) {
    $bmp = Render $s
    [pscustomobject]@{ Size = $s; Bytes = [byte[]]$(if ($s -ge 64) { Get-PngBytes $bmp } else { Get-DibBytes $bmp }); Bitmap = $bmp }
}
New-Item -ItemType Directory -Force $OutDir | Out-Null
$ico = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter $ico
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $dim = if ($i.Size -ge 256) { 0 } else { $i.Size }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i.Bytes.Length); $w.Write([uint32]$offset)
    $offset += $i.Bytes.Length
}
foreach ($i in $images) { $w.Write($i.Bytes) }
$w.Flush()
$icoPath = Join-Path $OutDir 'DropScan.ico'
[System.IO.File]::WriteAllBytes($icoPath, $ico.ToArray())
($images | Where-Object Size -eq 256).Bitmap.Save((Join-Path $OutDir 'DropScan-256.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$images | ForEach-Object { $_.Bitmap.Dispose() }
Write-Host "Wrote $icoPath ($($ico.Length) bytes, sizes: $($sizes -join ', '))"
