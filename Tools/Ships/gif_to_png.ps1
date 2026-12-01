# Convierte las imágenes de naves de Assets/Art/Ships de GIF a PNG (la app solo carga PNG y JPG).
# Usa el primer fotograma y reduce a 512 px por el lado mayor, como hace la ficha al arrastrar una imagen.
#
#   powershell -File Tools/Ships/gif_to_png.ps1 [-Folder Assets/Art/Ships] [-Size 512] [-KeepGif]
#
# Escribe <nombre>.png y su .png.meta (GUID nuevo); borra el .gif y su .meta salvo con -KeepGif.
param(
    [string]$Folder = (Join-Path $PSScriptRoot "..\..\Assets\Art\Ships"),
    [int]$Size = 512,
    [switch]$KeepGif
)
Add-Type -AssemblyName System.Drawing
$Folder = (Resolve-Path $Folder).Path
$done = 0
foreach ($gif in Get-ChildItem -Path $Folder -Filter *.gif) {
    $png = Join-Path $Folder ([IO.Path]::GetFileNameWithoutExtension($gif.Name) + ".png")
    if (Test-Path $png) { Write-Host "Ya existe, se salta: $($gif.Name)"; continue }

    $src = [System.Drawing.Image]::FromFile($gif.FullName)
    try {
        $scale = [Math]::Min(1.0, $Size / [Math]::Max($src.Width, $src.Height))
        $w = [Math]::Max(1, [int][Math]::Round($src.Width * $scale))
        $h = [Math]::Max(1, [int][Math]::Round($src.Height * $scale))
        $bmp = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.DrawImage($src, 0, 0, $w, $h)
        $g.Dispose()
        $bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    } finally { $src.Dispose() }

    $guid = [guid]::NewGuid().ToString("N")
    [IO.File]::WriteAllText("$png.meta", "fileFormatVersion: 2`nguid: $guid`n")
    if (-not $KeepGif) {
        Remove-Item $gif.FullName
        if (Test-Path "$($gif.FullName).meta") { Remove-Item "$($gif.FullName).meta" }
    }
    $done++
}
Write-Host "Convertidas: $done"
