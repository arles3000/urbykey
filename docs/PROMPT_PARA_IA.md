# Contexto del proyecto UrbiKey (para otra IA)

Eres un ingeniero senior de C#/.NET y seguridad. Vas a continuar el proyecto **UrbiKey**. Lee todo esto antes de tocar código.

## Qué es

UrbiKey es una **bóveda local de credenciales para Windows**: una app de consola en C# / .NET 10 que guarda usuarios, claves y datos de acceso en un archivo cifrado. Es **100 % local**: sin red, sin servidores, sin servicios de terceros. El dueño (desarrollador C#/.NET y TypeScript) la pidió así por seguridad. **No propongas servicios externos, nube ni gestores de terceros.**

- Repo: https://github.com/arles3000/urbykey (rama `main`, protegida: todo cambio entra por Pull Request aprobado por el dueño), con un tag por versión (`v1.0.0` ... `v1.9.4`).
- Versión actual: **1.9.4**. Se cambia solo en `<Version>` de `src/UrbiKey/UrbiKey.csproj` y se anota en `CHANGELOG.md`.
- Pruebas: 123 (xUnit), todas pasan.

## Cómo se usa

- **Doble clic en `urbikey.exe`** abre un menú guiado (`Cli/Interactive.cs`). Es el modo principal: el usuario final no tiene que saber comandos.
  - Primera vez: 3 pasos (carpeta de la bóveda, carpeta del archivo llave, clave maestra). En cada lugar elegido se crea una carpeta `UrbiKey`.
  - Día a día: clave maestra (+ código del celular si está activo) y menú numerado.
- **Modo comandos** (`Cli/Commands.cs`): `urbikey init|add|get|list|search|remove|passwd|totp on/off/status/rescue|gen|where|guia|version|help`, opciones `--vault`, `--keyfile`.

## Seguridad (no negociable)

| Pieza | Detalle |
|---|---|
| Cifrado | AES-256-GCM (`System.Security.Cryptography.AesGcm`), tag 16 B, nonce 12 B al azar en **cada** guardado |
| Llave | Argon2id (`Konscious.Security.Cryptography.Argon2`): 64 MiB, 3 pasadas, 4 hilos, salt 16 B |
| Segundo factor real | Archivo llave (64 B al azar). Entra como `KnownSecret = SHA-256(archivo llave)` en Argon2id |
| Cabecera | `"URBK"(4) | versión(1) | flags(1) | memKiB(4) | pasadas(4) | hilos(1) | salt(16) | nonce(12)` = 43 B, va como **dato asociado** de GCM |
| TOTP | RFC 6238, 6 dígitos / 30 s, Google o Microsoft Authenticator vía QR. **Solo controla la puerta del programa, no cifra el archivo**. Cada código sirve una vez (`TotpLastStep` en la bóveda) |
| Códigos de rescate | 8 códigos `XXXX-XXXX` de un solo uso; se guarda solo su SHA-256 dentro de la bóveda |
| Espera tras fallar | 5 s, 10 s, 20 s… hasta 5 min (`Cli/UnlockGuard.cs`), contador en `config.json` |
| Portapapeles | Se borra a los 20 s, con Ctrl+C, al cerrar la ventana (SIGHUP) o al apagar (SIGTERM); se marca para no entrar al historial Win+V ni a la nube |
| Inactividad | 5 min sin teclas con la bóveda abierta, en cualquier pantalla: `Cli/IdleWatch.cs` mete un Enter y la lectura lanza `IdleTimeoutException` (no hereda de `UrbiException`) |
| Guardado | Atómico (`.tmp` + `File.Replace`), deja `urbi.keys.bak` cifrado |

Reglas: nunca inventar cifrado propio; nunca guardar la clave maestra en disco; nunca imprimir secretos en logs ni en errores; borrar buffers con `CryptographicOperations.ZeroMemory`; el error de clave/llave/código incorrecto es `WrongCredentialsException`.

## Archivos del usuario

| Archivo | Dónde | Contenido |
|---|---|---|
| `config.json` | `%USERPROFILE%\.urbikey\` (o `URBIKEY_HOME`) | Solo rutas, tema e intentos fallidos. **Nada secreto**. Guardado atómico con `config.json.bak`; `URBIKEY_VAULT`/`--vault` no se graban (salvo al crear) |
| `urbi.keys` | Elegido al inicio (sugerido `Documentos\UrbiKey`) | La bóveda cifrada |
| `urbi.keyfile` | Elegido al inicio (ideal un USB) | El archivo llave |

Variables: `URBIKEY_HOME`, `URBIKEY_VAULT`, `URBIKEY_KEYFILE`.

## Estructura del código

```
src/UrbiKey/
  Program.cs            Sin argumentos -> Interactive; con argumentos -> Commands
  AppInfo.cs            Versión y título (salen del .csproj)
  UrbiException.cs      UrbiException (error para el usuario) y WrongCredentialsException
  Crypto/               VaultCrypto (formato + AES-GCM), KeyDerivation (Argon2id + archivo llave),
                        KdfParams, Totp, Base32, RecoveryCodes, PasswordGenerator
  Vault/                VaultData/Entry (modelo JSON), VaultSession (abrir/guardar/cambiar clave/mover),
                        AtomicFile, Validation (correo y URL), PasswordReview, BrowserCsv
  Cli/                  Interactive (menú), Commands (CLI), Actions (lógica compartida),
                        Tools (revisar, importar, respaldo, mover), ConsoleIO (leer secretos),
                        Clipboard (Win32), Theme (colores), ConsoleLogo, QrConsole, Guia, AppConfig, UnlockGuard
  Assets/               logo.txt (logo en píxeles, embebido), urbikey.ico
tests/UrbiKey.Tests/    Unidad + CliTests (corren el urbikey.exe real con stdin redirigido)
scripts/                publish.ps1, make-logo.ps1, make-icon.ps1, make-docx.py
docs/                   UrbiKey_Descripcion.docx, este archivo
```

## Funciones del menú guiado

Menú principal: 1 Mis credenciales (buscar/elegir) · 2 Guardar nueva · 3 Generar clave · 4 Código del celular · 5 Cambiar clave maestra · 6 Revisar mis claves · 7 Ver por grupo · 8 Importar del navegador (CSV) · 9 Respaldo · M Mover archivos · Ctrl+T Color de fondo · G Guía · 0 Salir.

Dentro de una credencial: 1 Copiar clave · 2 Copiar usuario · 3 Usuario y luego clave · 4 Ver clave · 5 Cambiar datos · 6 Claves anteriores (últimas 3) · 7 Borrar · 0 Volver.

Otros: lista ordenada por más usadas; búsqueda sin mayúsculas ni tildes (nunca dentro de la clave); número fuera de rango no se busca como texto; cierre tras 5 min sin uso en cualquier pantalla; toda lista numerada tiene "0. Volver" (0 o Enter = volver sin guardar, `CancelledException`; el menú vuelve directo); 6 temas (crema por defecto).

## Preferencias del dueño (respétalas)

- Responder en **español**, corto y simple, con tablas.
- Pensar en el **usuario final**: todo guiado, con doble clic, sin comandos.
- **Orden lógico** al guardar/editar: nombre, grupo, usuario, correo, tipo de clave e **inmediatamente** la clave, web, notas.
- Correo y web **opcionales**, pero validados si se escriben.
- Logo del conejo de **44 px de ancho (15 líneas)**; rechazó uno más pequeño.
- Fondos claros (le molestan los negros). Cambio de color con **Ctrl+T**, no con una letra sola.
- **No tocar la ventana** de Windows Terminal (maximizar/mover la congeló en v1.8.1).

## Cómo trabajar

1. Lee el archivo antes de cambiarlo y sigue el estilo existente (C# moderno, `Nullable` y `TreatWarningsAsErrors` activos).
2. Al cambiar algo visible: sube la versión, anota en `CHANGELOG.md` y actualiza `Guia.cs` si aplica.
3. Agrega o ajusta pruebas. Si cambias el orden de preguntas o números del menú, **actualiza las entradas de `CliTests.cs`**.
4. Verifica y publica con:
   ```powershell
   .\scripts\publish.ps1
   ```
   Corre las pruebas, crea `dist\urbikey.exe` (un solo archivo, ~11 MB, trimming) y su huella `.sha256`.
5. Haz commit y tag (`git tag vX.Y.Z`).
6. Nunca leas ni muestres la bóveda real del usuario; para probar usa `URBIKEY_HOME` en una carpeta temporal.
