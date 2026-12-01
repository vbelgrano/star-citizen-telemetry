# Convierte las imagenes de naves (GIF/PNG/JPG) a PNG de como mucho 512 px y las deja en la carpeta que lee la app.
# Uso:  powershell -ExecutionPolicy Bypass -File Tools\Ships\import_images.ps1 [-Source carpeta] [-Dest carpeta]
param(
    [string]$Source = (Join-Path $PSScriptRoot "..\..\Assets\Art\Ships"),
    [string]$Dest = (Join-Path $env:USERPROFILE "AppData\LocalLow\Kiwogames.com\SC Telemetry\ships"),
    [int]$MaxSize = 512
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path $Dest | Out-Null
$done = 0
foreach ($file in Get-ChildItem -LiteralPath $Source -File | Where-Object { $_.Extension -in ".gif", ".png", ".jpg", ".jpeg" }) {
    $img = [System.Drawing.Image]::FromFile($file.FullName)
    $scale = [Math]::Min(1.0, $MaxSize / [Math]::Max($img.Width, $img.Height))
    $w = [int]($img.Width * $scale)
    $h = [int]($img.Height * $scale)
    $bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($img, 0, 0, $w, $h)
    $bmp.Save((Join-Path $Dest ($file.BaseName + ".png")), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose(); $img.Dispose()
    $done++
}
Write-Output "$done imagenes en $Dest"
