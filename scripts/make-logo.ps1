# Convierte assets\logo.png en src\UrbiKey\Assets\logo.txt (píxeles para la consola).
# Uso: .\scripts\make-logo.ps1 [-Width 24]   (24 = 8 líneas; 44 = 15 líneas)
# Fondo: si el PNG es transparente, el fondo es lo transparente; si no, lo muy oscuro.
# Formato: primera línea "ancho alto"; luego una línea por fila con colores RRGGBB separados por espacio, "-" = fondo.
param([int]$Width = 24, [int]$DarkThreshold = 45)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$src = [System.Drawing.Bitmap]::FromFile((Join-Path $root 'assets\logo.png'))
try {
    $transparent = $src.GetPixel(0, 0).A -lt 128
    $isBackground = {
        param($c)
        if ($transparent) { $c.A -lt 128 } else { [Math]::Max($c.R, [Math]::Max($c.G, $c.B)) -le $DarkThreshold }
    }

    # Recorta el fondo alrededor del dibujo
    $minX = $src.Width; $minY = $src.Height; $maxX = 0; $maxY = 0
    for ($y = 0; $y -lt $src.Height; $y += 2) {
        for ($x = 0; $x -lt $src.Width; $x += 2) {
            if (-not (& $isBackground $src.GetPixel($x, $y))) {
                if ($x -lt $minX) { $minX = $x }; if ($x -gt $maxX) { $maxX = $x }
                if ($y -lt $minY) { $minY = $y }; if ($y -gt $maxY) { $maxY = $y }
            }
        }
    }
    $cropW = $maxX - $minX + 1; $cropH = $maxY - $minY + 1
    $height = [int][Math]::Round($Width * $cropH / $cropW)
    if ($height % 2 -ne 0) { $height++ }  # 2 filas de píxeles por línea de consola

    $small = New-Object System.Drawing.Bitmap $Width, $height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($small)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($src, (New-Object System.Drawing.Rectangle 0, 0, $Width, $height), $minX, $minY, $cropW, $cropH, [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("$Width $height")
    for ($y = 0; $y -lt $height; $y++) {
        $row = for ($x = 0; $x -lt $Width; $x++) {
            $c = $small.GetPixel($x, $y)
            if (& $isBackground $c) { '-' } else { '{0:X2}{1:X2}{2:X2}' -f $c.R, $c.G, $c.B }
        }
        $lines.Add(($row -join ' '))
    }
    $small.Dispose()
    $out = Join-Path $root 'src\UrbiKey\Assets\logo.txt'
    [System.IO.File]::WriteAllLines($out, $lines)
    Write-Host "Logo: $out ($Width x $height pixeles, $($height / 2) lineas, fondo transparente: $transparent)"
} finally {
    $src.Dispose()
}
