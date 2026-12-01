<#
.SYNOPSIS
  Extrae el esquema gRPC de telemetría de StarCitizen.exe y regenera el código C# para Unity.

.DESCRIPTION
  1. Tools/ProtoDump lee los descriptores protobuf embebidos en el ejecutable y escribe
     Protos/<Version>/sc/game/telemetry/v1/*.proto (reconstruidos, sin inventar nada).
  2. protoc + grpc_csharp_plugin (paquete NuGet Grpc.Tools) generan el cliente en
     Assets/Scripts/Grpc/Generated (solo cliente, sin servidor).
  Ejecutar tras cada parche del juego y revisar el diff de Protos/ para ver qué ha cambiado.

.EXAMPLE
  ./Tools/Update-TelemetryProtos.ps1 -Version 4.10.3
  ./Tools/Update-TelemetryProtos.ps1 -Version 5.0.0 -GameDir "C:\Program Files\Roberts Space Industries\StarCitizen\PTU"
#>
param(
    [Parameter(Mandatory = $true)] [string] $Version,
    [string] $GameDir = "C:\Program Files\Roberts Space Industries\StarCitizen\LIVE",
    [string] $GrpcToolsVersion = "2.67.0"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $GameDir "Bin64\StarCitizen.exe"
$protoDir = Join-Path $root "Protos\$Version"
$genDir = Join-Path $root "Assets\Scripts\Grpc\Generated"

if (-not (Test-Path $exe)) { throw "No se encuentra $exe" }

Write-Host "1/3 Extrayendo esquema de $exe ..."
dotnet run --project (Join-Path $PSScriptRoot "ProtoDump") -- $exe $protoDir
if ($LASTEXITCODE -ne 0) { throw "ProtoDump falló" }
Get-ChildItem $protoDir -Recurse -Filter *.desc | Remove-Item

$tools = Join-Path $env:USERPROFILE ".nuget\packages\grpc.tools\$GrpcToolsVersion\tools\windows_x64"
if (-not (Test-Path (Join-Path $tools "protoc.exe"))) {
    Write-Host "2/3 Descargando Grpc.Tools $GrpcToolsVersion (restore de Tools/Tests.DotNet) ..."
    dotnet restore (Join-Path $PSScriptRoot "Tests.DotNet") | Out-Null
}

Write-Host "3/3 Generando C# en $genDir ..."
$protos = Get-ChildItem (Join-Path $protoDir "sc\game\telemetry\v1") -Filter *.proto |
    ForEach-Object { "sc/game/telemetry/v1/" + $_.Name }
& (Join-Path $tools "protoc.exe") -I $protoDir --csharp_out=$genDir --grpc_out=$genDir --grpc_opt=no_server `
    "--plugin=protoc-gen-grpc=$(Join-Path $tools 'grpc_csharp_plugin.exe')" @protos
if ($LASTEXITCODE -ne 0) { throw "protoc falló" }

Write-Host "Hecho. Revisa los cambios en Protos/$Version y actualiza Assets/Scripts/Grpc/Adapters si hay campos nuevos."
Write-Host "Para que los tests .NET usen este esquema: dotnet test Tools/Tests.DotNet -p:ProtoVersion=$Version"
