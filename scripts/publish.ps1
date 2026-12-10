# Crea dist\urbikey.exe (un solo archivo, no necesita .NET instalado).
# Uso: .\scripts\publish.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'

dotnet test (Join-Path $root 'UrbiKey.slnx')
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas fallaron. No se publica.' }

dotnet publish (Join-Path $root 'src\UrbiKey\UrbiKey.csproj') -c Release -o $dist
if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación.' }

# Atajo: 'urbi' hace lo mismo que 'urbikey'
Set-Content -LiteralPath (Join-Path $dist 'urbi.cmd') -Value '@"%~dp0urbikey.exe" %*' -Encoding ascii

Write-Host ''
Write-Host "Listo: $dist\urbikey.exe"
Write-Host 'Para usarlo desde cualquier carpeta, agrega esa carpeta al PATH de tu usuario.'
