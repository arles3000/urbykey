# Seguridad

## Reportar una vulnerabilidad

**No abras un issue público.** Usa el reporte privado de GitHub:
pestaña **Security** → **Report a vulnerability** en este repositorio.

Incluye, si puedes:

- La versión (`urbikey version`).
- Los pasos para reproducirlo.
- Qué logra un atacante con eso (leer claves, saltarse un control, dañar la bóveda…).

Cuando esté corregido se publica una versión nueva en Releases y, si quieres, se te da crédito.

## Versiones con soporte

Solo la última versión publicada en **Releases** recibe correcciones de seguridad.

## Qué cubre

- El cifrado de la bóveda: AES-256-GCM, Argon2id y el archivo llave.
- Cómo se manejan la clave maestra, el portapapeles, la pantalla y los archivos que escribe UrbiKey.
- El `urbikey.exe` publicado en Releases.

## Qué no cubre (por diseño)

- **Un equipo con malware.** Quien controla tu Windows puede leer lo que escribes y lo que ves en pantalla.
- **El código del celular y la espera tras fallos.** Son controles al abrir con este programa; no cifran el archivo.
- **Quien ya tiene tu clave maestra y tu archivo llave.**

## Comprobar que el exe es el original

1. Descárgalo solo desde **Releases** de este repositorio.
2. En PowerShell, en la carpeta de la descarga:

   ```powershell
   Get-FileHash .\urbikey.exe -Algorithm SHA256
   ```

   Debe coincidir con `urbikey.exe.sha256` y con la huella que aparece en las notas del release.
3. Los releases posteriores a v1.9.4 son **inmutables**: nadie puede cambiar sus archivos después de publicados,
   y GitHub los firma. Con GitHub CLI puedes confirmar que tu archivo es exactamente el publicado:

   ```powershell
   gh release verify-asset vX.Y.Z .\urbikey.exe -R arles3000/urbykey
   ```
