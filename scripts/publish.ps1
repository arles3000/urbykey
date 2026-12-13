# Crea dist\urbikey.exe (un solo archivo, no necesita .NET instalado).
# Uso:
#   .\scripts\publish.ps1        -> .exe normal (single-file)
#   .\scripts\publish.ps1 -Aot   -> .exe en código nativo (más difícil de descompilar).
#                                   Requiere en Visual Studio la carga "Desarrollo para el escritorio con C++".
param([switch]$Aot)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$project = Join-Path $root 'src\UrbiKey\UrbiKey.csproj'

dotnet test (Join-Path $root 'UrbiKey.slnx')
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas fallaron. No se publica.' }

if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }

if ($Aot) {
    # .NET llama a vcvarsall.bat de Visual Studio para hallar el enlazador de C++, y ese busca vswhere.exe en el PATH.
    $oldPath = $env:PATH
    $installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
    if (Test-Path -LiteralPath (Join-Path $installer 'vswhere.exe')) { $env:PATH = "$installer;$env:PATH" }
    try {
        dotnet publish $project -c Release -o $dist -p:PublishAot=true -p:PublishSingleFile=false -p:EnableCompressionInSingleFile=false
    } finally {
        $env:PATH = $oldPath
    }
} else {
    dotnet publish $project -c Release -o $dist
}
if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación.' }

# Atajo: 'urbi' hace lo mismo que 'urbikey'
Set-Content -LiteralPath (Join-Path $dist 'urbi.cmd') -Value '@"%~dp0urbikey.exe" %*' -Encoding ascii

# Huella del .exe: guárdala aparte para saber si alguien lo cambió.
$exe = Join-Path $dist 'urbikey.exe'
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
Set-Content -LiteralPath "$exe.sha256" -Value "$hash  urbikey.exe" -Encoding ascii

$version = (& $exe version)
Write-Host ''
Write-Host "Listo: $exe ($version)"
Write-Host "SHA-256: $hash"
Write-Host 'Para usarlo desde cualquier carpeta, agrega esa carpeta al PATH de tu usuario.'
