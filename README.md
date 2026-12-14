# UrbiKey

Bóveda local de credenciales para Windows. Sin red, sin servicios externos.

## Cómo protege

| Pieza | Qué hace |
|---|---|
| Clave maestra | Lo que sabes |
| Archivo llave (`urbi.keyfile`) | Lo que tienes (ideal en un USB) |
| Argon2id (64 MiB, 3 pasadas) | Une las dos en la llave AES |
| AES-256-GCM | Cifra `urbi.keys` y detecta cualquier cambio |
| Código del celular (opcional) | Control extra al abrir. **No** cifra el archivo |

Sin la clave maestra **y** el archivo llave, `urbi.keys` no abre.

## Descargar

Baja `urbikey.exe` del **[último release](https://github.com/arles3000/urbykey/releases/latest)**.
Es un solo archivo y no necesita instalar .NET: ábrelo con doble clic.

Antes de usarlo, comprueba que nadie lo cambió. En PowerShell, en la carpeta de la descarga:

```powershell
Get-FileHash .\urbikey.exe -Algorithm SHA256
```

Debe dar la huella que aparece en las notas del release.
Con GitHub CLI también puedes usar `gh release verify-asset <versión> .\urbikey.exe -R arles3000/urbykey`.

> Bájalo solo de esa página. Windows puede decir "Windows protegió su PC" porque el exe no está firmado:
> usa "Más información → Ejecutar de todas formas" solo si la huella coincide.

## Compilar desde el código

```powershell
.\scripts\publish.ps1
```

Crea `dist\urbikey.exe` (un solo archivo, no necesita .NET) y `dist\urbi.cmd` (atajo).
Copia esa carpeta donde quieras y agrégala al PATH de tu usuario.
Con `-Aot` sale igual que el del release (necesita la carga C++ de Visual Studio).

## Uso fácil: doble clic

Haz doble clic en `urbikey.exe`.

- **Primera vez:** te guía en 2 pasos (archivo llave y clave maestra). Si hay un USB conectado, lo ofrece primero.
- **Día a día:** pide la clave maestra (y el código del celular si lo activaste) y abre un menú numerado.
- **Muchas claves de una vez:** la opción 8 (y el final de la primera vez) importa un CSV: la plantilla de UrbiKey
  llena en Excel o el archivo que exportan Chrome, Edge o Firefox. Si una fila tiene un problema no importa nada;
  si importa, **sobrescribe y borra el CSV**, porque tiene las claves sin cifrar.
- En la clave maestra, escribe `?` para ver la guía.
- El menú se cierra solo tras 5 minutos sin uso.

La misma guía sale con `urbikey guia`.

## Uso con comandos

```powershell
urbikey init --keyfile E:\urbi.keyfile   # crea la bóveda; E: es el USB
urbikey add correo                       # guarda usuario y clave
urbikey add banco --gen 30               # clave al azar de 30 caracteres
urbikey get correo                       # copia la clave 20 s y la borra
urbikey get correo --user                # copia el usuario
urbikey list
urbikey remove correo
urbikey passwd                           # cambia la clave maestra
urbikey totp on                          # activa el código del celular
urbikey totp off
urbikey gen 24                           # genera una clave y la copia
urbikey where                            # muestra dónde están los archivos
```

Opciones para cualquier comando: `--vault <ruta>` y `--keyfile <ruta>`.

## Archivos

| Archivo | Dónde | Secreto |
|---|---|---|
| `config.json` | `%USERPROFILE%\.urbikey\` | No, solo rutas |
| `urbi.keys` | `%USERPROFILE%\.urbikey\` | Sí, cifrado |
| `urbi.keys.bak` | Al lado | Versión anterior, cifrada |
| `urbi.keyfile` | Donde elegiste | Sí, cuídalo |

Variables: `URBIKEY_HOME`, `URBIKEY_VAULT`, `URBIKEY_KEYFILE`.

## Formato de `urbi.keys` (v1)

```
"URBK"(4) | versión(1) | flags(1) | memoriaKiB(4) | pasadas(4) | hilos(1) | salt(16) | nonce(12) | datos(n) | tag(16)
```

La cabecera va como dato asociado de AES-GCM. Nonce nuevo en cada guardado.
Llave = Argon2id(clave maestra, salt, secreto = SHA-256(archivo llave)).

## Si alguien descompila el .exe

Puede ver la lógica. Eso no abre tu bóveda: la seguridad está en la clave maestra y el archivo llave, no en esconder el código.
El `.exe` no guarda ningún secreto.

El riesgo real es otro: que alguien **cambie** tu `.exe` por uno que robe la clave maestra. Para eso:

- `publish.ps1` guarda `dist\urbikey.exe.sha256`. Guarda esa huella aparte y compárala con `Get-FileHash urbikey.exe`.
- `publish.ps1 -Aot` compila a código nativo, más difícil de leer (necesita la carga C++ de Visual Studio).
  Los exe de GitHub se publican así desde la 1.9.6.

## Límites conocidos

- Mientras la bóveda está abierta, los secretos viven en memoria como `string` de .NET y no se pueden borrar a mano.
- El código del celular protege la puerta del programa, no el archivo.
- Solo Windows (usa el portapapeles nativo y lo saca del historial Win+V).

## Respaldo

Guarda copia de `urbi.keys` y de `urbi.keyfile` en lugares distintos.
Si pierdes la clave maestra o el archivo llave, no hay forma de recuperar nada.

## Pruebas

```powershell
dotnet test
```
