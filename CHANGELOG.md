# Cambios

La versión se cambia solo en `src/UrbiKey/UrbiKey.csproj` (`<Version>`).
Sale en el banner, en el título de la ventana y con `urbikey version`.

## 1.9.8 - 2026-12-14

- Arreglo: al abrir UrbiKey con el acceso directo o con doble clic y maximizar, la parte de abajo y el borde
  derecho salían negros. Pasaba desde la 1.9.6: el exe AOT arranca antes de que Windows Terminal termine de
  preparar la ventana, y este pisaba el color de fondo pedido. Ahora el color se vuelve a pedir durante los
  primeros segundos y en cada pantalla nueva. No se toca la ventana.

## 1.9.7 - 2026-12-13

- La opción 8 ahora es **Importar claves desde un archivo CSV**: sirve la plantilla de UrbiKey
  (nombre, grupo, usuario, correo, clave, web, notas), que se crea desde la misma opción para llenarla en Excel,
  o el archivo que exportan Chrome, Edge y Firefox. También se ofrece al final de la primera vez.
- Todo o nada: si una fila tiene un problema (falta el nombre o la clave, correo o web mal escritos, nombre repetido,
  o un nombre que ya existe con otros datos), dice qué fila es (sin mostrar la clave) y no importa ni borra nada.
- Antes de importar avisa que el archivo se borrará y pide escribir BORRAR. Guarda la bóveda, comprueba en el
  disco que cada clave quedó adentro y recién ahí sobrescribe el CSV y lo borra (no va a la papelera).
  Antes el borrado era opcional.
- Acepta `,` o `;` y el CSV de Excel en UTF-8 o en ANSI (las tildes salen bien). Si el archivo está abierto
  en Excel o se sube a la nube, lo avisa.

## 1.9.6 - 2026-12-12

- El exe de GitHub se publica compilado a código nativo (AOT): es mucho más difícil de descompilar
  y pesa menos (3,7 MB en vez de 10,9 MB). Se usa igual y abre las mismas bóvedas.
- `publish.ps1 -Aot` encuentra solo las herramientas de C++ de Visual Studio.

## 1.9.5 - 2026-12-12

- Aviso de nube: si la bóveda o el archivo llave quedan en una carpeta que se sincroniza
  (OneDrive, Dropbox, Google Drive, iCloud), UrbiKey lo dice al elegir la carpeta (y pregunta si usarla igual),
  en el menú principal y en `urbikey where`.
- Primera vez: si Documentos se sube a OneDrive, la carpeta sugerida pasa a ser `C:\Users\<tú>\UrbiKey` (queda solo en este equipo).
- Al cambiar la clave maestra, explica claro que los respaldos viejos siguen abriendo con la clave vieja
  y ofrece hacer un respaldo nuevo en ese momento.
- Nueva opción **L. Archivo llave nuevo**: si perdiste el USB o alguien pudo copiar la llave, crea una nueva,
  vuelve a cifrar la bóveda con ella y comprueba que abre. La vieja deja de abrir la bóveda (los respaldos
  viejos sí siguen abriendo con ella, y lo avisa). Pide la clave maestra para confirmar.
- Si al abrir no está el archivo llave, puedes escribir dónde está tu respaldo de la llave: se usa solo esa vez.
- Cambiar la clave maestra ya no deja la sesión a medias si no se pudo guardar.

## 1.9.4 - 2026-12-11

- Toda lista numerada tiene "0. Volver": 0 o Enter solo vuelven al menú sin guardar nada
  (respaldo, mover archivos, ver por grupo). En la primera vez dice "0. Salir".
- "Escribe la carpeta": Enter solo = volver (antes volvía a preguntar para siempre).
- "¿La clave?" al guardar una credencial: 0 o Enter = volver sin guardar. Al editar, Enter deja la clave igual y 0 = volver.
- "Clave a guardar" y "Nueva clave maestra": Enter sin escribir nada = volver.
- El respaldo pregunta los dos destinos antes de copiar: volver a mitad no deja una copia a medias.
- "Número no válido" ahora dice entre qué números elegir.

## 1.9.3 - 2026-12-11

- El cierre por 5 minutos sin uso ahora funciona en cualquier pantalla, no solo en el menú principal.
  Antes, después de "Ver la clave en pantalla" (o cualquier opción) el "Presiona Enter" esperaba para siempre
  con la clave a la vista. Ahora se cierra la bóveda, se borra la pantalla y el portapapeles.
- Si se cierra la ventana con la X (o se apaga el PC) durante los 20 s, el portapapeles también se borra.
  Antes solo se borraba con Ctrl+C. Aplica también al usuario copiado en "usuario y luego clave".
- `URBIKEY_VAULT`, `URBIKEY_KEYFILE`, `--vault` y `--keyfile` ya no se quedan grabadas en `config.json`
  al fallar la clave, cambiar el color o mover archivos. Mandan solo en esa ejecución (salvo al crear la bóveda).
- `config.json` se guarda sin riesgo de quedar a medias y deja `config.json.bak`. Si está dañado se usa esa copia;
  si tampoco sirve, el error dice qué archivo es en vez de "Error inesperado".
- Cada código del celular sirve una sola vez (se guarda el último usado dentro de la bóveda).
  Si la hora del PC se atrasa, no bloquea la entrada.
- Si la bóveda abre pero su contenido está dañado: error claro y la llave se borra de la memoria.

## 1.9.2 - 2026-12-11

- Ctrl+T ya no se queda en "Presiona Enter": vuelve directo al menú, así se puede presionar varias veces seguidas.
- Ctrl+T también funciona en la pantalla de la clave maestra (no gasta intento).
- El menú muestra el fondo actual.

## 1.9.1 - 2026-12-11

- El color de fondo ahora cambia con Ctrl+T. Una T sola ya no hace nada, para no cambiarlo sin querer.

## 1.9.0 - 2026-12-11

- 6 colores de fondo: Crema (nuevo por defecto), Azul niebla, Gris perla, Verde salvia, Blanco y Oscuro.
- La tecla T pasa al siguiente color y lo guarda en `config.json` (`themeName`).
- Colores de 24 bits; el QR siempre sale negro sobre blanco para que el celular lo lea.

## 1.8.4 - 2026-12-11

- Al maximizar Windows Terminal, la parte nueva de la ventana ya sale clara (vuelve OSC 11, sin tocar la ventana).

## 1.8.3 - 2026-12-11

- Se quita todo lo que tocaba la ventana (maximizar y color del borde). Vuelve el comportamiento estable de la 1.8.0.
- Para centrarla: Windows Terminal > Configuración > Inicio > "Centrar al iniciar".

## 1.8.2 - 2026-12-11

- Arreglo: en Windows Terminal la ventana se congelaba al intentar maximizarla. Ya no se toca su ventana.
- Maximizar queda solo para la consola clásica. En Windows Terminal: Configuración > Inicio > Modo de inicio > Maximizado.

## 1.8.1 - 2026-12-11

- La ventana se abre maximizada (consola clásica y Windows Terminal).
- En Windows Terminal, el borde negro de la ventana también queda claro.

## 1.8.0 - 2026-12-11

- Fondo blanco con letra negra al abrir con doble clic (tema claro, por defecto).
- [T] en el menú cambia entre fondo blanco y negro; se guarda en `config.json`.
- En tema claro, lo blanco del logo se pinta gris azulado para que se vea.
- Al salir, la ventana vuelve a sus colores de antes.

## 1.7.0 - 2026-12-10

- [9] Respaldo con un clic: copia la bóveda (y el archivo llave, juntos o en otro lugar) a una carpeta `Respaldo_fecha`. Comprueba la copia con SHA-256.
- [M] Mover mis archivos: mueve la bóveda o el archivo llave; comprueba la copia antes de borrar la vieja y actualiza `config.json`.
- [6] Revisar mis claves: débiles, repetidas o de más de 180 días. Permite cambiarlas ahí mismo.
- Copiar el usuario y luego la clave (Enter entre las dos).
- [8] Importar del navegador (CSV de Chrome, Edge o Firefox). No repite las que ya tienes y ofrece borrar el CSV.
- Historial: guarda las 3 claves anteriores de cada credencial.
- Grupos (categorías) y [7] Ver por grupo. La búsqueda también mira el grupo.
- Espera tras fallar: 5 s, 10 s, 20 s... hasta 5 min. Se reinicia al entrar bien.
- `.exe` más liviano: de 38 MB a 11 MB (trimming del runtime de .NET).

## 1.6.1 - 2026-12-10

- El `.exe` tiene el ícono del conejo (`scripts\make-icon.ps1` lo crea desde `assets\logo_square.png`).

## 1.6.0 - 2026-12-10

- Nuevo dato opcional: correo electrónico, con formato validado (nombre@correo.com).
- Página web validada: solo http o https. Si escribes "sitio.com", se guarda como "https://sitio.com/".
- Si el formato está mal, lo vuelve a pedir; Enter lo salta.
- La búsqueda también mira el correo.

## 1.5.0 - 2026-12-10

- Cambiar datos: ahora también el nombre. Cada dato muestra el valor actual; Enter lo deja igual y "-" lo deja vacío.
- La clave se puede dejar como está al editar.
- Orden lógico al guardar: usuario, luego tipo de clave e inmediatamente la clave, luego web y notas.

## 1.4.3 - 2026-12-10

- Vuelve el logo de 44 píxeles (15 líneas): el de 24 no se veía bien.

## 1.4.2 - 2026-12-10

- Logo más pequeño: 24 píxeles de ancho, 8 líneas (antes 15).

## 1.4.1 - 2026-12-10

- Logo nuevo (PNG con fondo transparente). `make-logo.ps1` detecta solo si el fondo es transparente u oscuro.

## 1.4.0 - 2026-12-10

- Primera vez en 3 pasos: carpeta de la bóveda, carpeta del archivo llave y clave maestra.
- En cada lugar elegido se crea una carpeta `UrbiKey`. Pueden ser la misma carpeta o dos distintas.
- Carpeta sugerida para la bóveda: `Documentos\UrbiKey`.
- Logo del conejo en píxeles al abrir (se regenera con `scripts\make-logo.ps1`).

## 1.3.0 - 2026-12-10

- Códigos de rescate: 8 códigos de un solo uso al activar el código del celular. Sirven si pierdes el celular.
- Opción 4 con el código activo: crear códigos nuevos o apagarlo. Comando `urbikey totp rescue`.
- Aviso en el menú cuando quedan 2 códigos de rescate o menos.
- La pantalla de inicio muestra dónde está la bóveda.

## 1.2.0 - 2026-12-10

- Menú más corto: la opción 1 busca, elige y luego copia, ve, cambia o borra.
- Un número que no está en la lista dice "No existe el número N" (antes lo buscaba como texto).
- Código del celular: ahora se muestra un QR para escanear. La clave manual queda de respaldo.

## 1.1.0 - 2026-12-10

- Versión visible en el banner y en el título de la ventana.
- Las credenciales más usadas van primero. El menú muestra las 3 más usadas.
- Buscar por nombre, usuario, web o notas (sin importar mayúsculas ni tildes). Nunca busca dentro de la clave.
- Al elegir una credencial: número, nombre o texto a buscar.
- Comando `urbikey search <texto>` y `urbikey list [texto]`.
- `publish.ps1` guarda la huella SHA-256 del `.exe` y acepta `-Aot` (código nativo).
- Enter vacío en la clave maestra ya no rompe el programa.

## 1.0.0 - 2026-12-10

- Bóveda con AES-256-GCM, Argon2id y archivo llave.
- Código del celular opcional (TOTP).
- Menú guiado al hacer doble clic.
