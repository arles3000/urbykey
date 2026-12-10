# Crea src\UrbiKey\Assets\urbikey.ico desde assets\logo_square.png.
# Recorta el espacio vacío para que el conejo se vea grande, y lo centra en un cuadrado.
# Uso: .\scripts\make-icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$srcPath = Join-Path $root 'assets\logo_square.png'
$outPath = Join-Path $root 'src\UrbiKey\Assets\urbikey.ico'
$sizes = 16, 24, 32, 48, 64, 128, 256

$src = [System.Drawing.Bitmap]::FromFile($srcPath)
try {
    # Recorta lo transparente
    $minX = $src.Width; $minY = $src.Height; $maxX = 0; $maxY = 0
    for ($y = 0; $y -lt $src.Height; $y += 2) {
        for ($x = 0; $x -lt $src.Width; $x += 2) {
            if ($src.GetPixel($x, $y).A -ge 64) {
                if ($x -lt $minX) { $minX = $x }; if ($x -gt $maxX) { $maxX = $x }
                if ($y -lt $minY) { $minY = $y }; if ($y -gt $maxY) { $maxY = $y }
            }
        }
    }
    $cropW = $maxX - $minX + 1; $cropH = $maxY - $minY + 1
    $side = [Math]::Max($cropW, $cropH)

    $pngs = foreach ($size in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $margin = [Math]::Max(1, [int]($size * 0.03))
        $scale = ($size - 2 * $margin) / $side
        $w = [int]($cropW * $scale); $h = [int]($cropH * $scale)
        $dest = New-Object System.Drawing.Rectangle ([int](($size - $w) / 2)), ([int](($size - $h) / 2)), $w, $h
        $g.DrawImage($src, $dest, $minX, $minY, $cropW, $cropH, [System.Drawing.GraphicsUnit]::Pixel)
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        , $ms.ToArray()
    }

    # Archivo .ico con cada tamaño guardado como PNG (Windows Vista en adelante)
    $fs = [System.IO.File]::Create($outPath)
    $bw = New-Object System.IO.BinaryWriter $fs
    $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $s = $sizes[$i]; $dim = if ($s -ge 256) { 0 } else { $s }
        $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
        $bw.Write([UInt16]1); $bw.Write([UInt16]32)
        $bw.Write([UInt32]$pngs[$i].Length); $bw.Write([UInt32]$offset)
        $offset += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $bw.Write($p) }
    $bw.Dispose()
    Write-Host "Icono: $outPath ($($sizes -join ', ') px)"
} finally {
    $src.Dispose()
}
