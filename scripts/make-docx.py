import sys
from docx import Document
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Cm, Pt, RGBColor

ROOT = r"C:\Users\Europa\Documents\Trabajo\Personales\UrbiKey"
OUT = ROOT + r"\docs\UrbiKey_Descripcion.docx"
BLUE = RGBColor(0x15, 0x65, 0xC0)
LIGHT = "E3F2FD"

doc = Document()
for s in doc.sections:
    s.left_margin = s.right_margin = Cm(2.2)
    s.top_margin = s.bottom_margin = Cm(2)

base = doc.styles["Normal"]
base.font.name = "Calibri"
base.font.size = Pt(11)
for name, size in (("Heading 1", 16), ("Heading 2", 13)):
    st = doc.styles[name]
    st.font.name = "Calibri"
    st.font.size = Pt(size)
    st.font.color.rgb = BLUE
    st.font.bold = True


def shade(cell, hex_color):
    tc_pr = cell._tc.get_or_add_tcPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), hex_color)
    tc_pr.append(shd)


def table(rows, header=True, widths=None):
    t = doc.add_table(rows=len(rows), cols=len(rows[0]))
    t.style = "Table Grid"
    t.alignment = WD_TABLE_ALIGNMENT.CENTER
    for i, row in enumerate(rows):
        for j, text in enumerate(row):
            cell = t.cell(i, j)
            cell.text = ""
            run = cell.paragraphs[0].add_run(text)
            run.font.size = Pt(10)
            if header and i == 0:
                run.bold = True
                run.font.color.rgb = RGBColor(0xFF, 0xFF, 0xFF)
                shade(cell, "1565C0")
            elif j == 0:
                run.bold = True
                shade(cell, LIGHT)
            if widths:
                cell.width = widths[j]
    doc.add_paragraph()
    return t


def bullet(bold, rest):
    p = doc.add_paragraph(style="List Bullet")
    p.add_run(bold).bold = True
    p.add_run(rest)


# Portada
p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
p.add_run().add_picture(ROOT + r"\assets\logo.png", width=Cm(7))

p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
r = p.add_run("UrbiKey")
r.bold = True
r.font.size = Pt(30)
r.font.color.rgb = BLUE

p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
r = p.add_run("Tu bóveda de claves, local y tuya")
r.font.size = Pt(14)
r.italic = True

p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
r = p.add_run("Versión 1.9.2")
r.font.size = Pt(10)
r.font.color.rgb = RGBColor(0x60, 0x60, 0x60)

doc.add_paragraph(
    "UrbiKey es una aplicación para Windows que guarda tus usuarios, claves y datos de acceso "
    "en un archivo cifrado en tu propio PC. No usa internet, no tiene servidores, no tiene cuentas "
    "en la nube y no depende de ninguna empresa. Tus claves se quedan contigo."
)

doc.add_heading("Por qué usarla", level=1)
bullet("100 % local. ", "Nada sale de tu equipo. No hay un servicio que pueda filtrar tus datos ni un plan que te cobren.")
bullet("Dos llaves para abrir. ", "Tu clave maestra (lo que sabes) y un archivo llave que puede ir en un USB (lo que tienes). "
       "Si alguien copia tu bóveda sin las dos, no la abre.")
bullet("Cifrado estándar. ", "AES-256-GCM, el mismo tipo que usan bancos y gobiernos. La llave se crea con Argon2id, "
       "que hace muy lento probar claves a la fuerza.")
bullet("Detecta cambios. ", "Si alguien modifica un solo byte del archivo, no abre y avisa.")
bullet("Fácil de usar. ", "Doble clic y un menú te guía paso a paso. No hay que aprender comandos.")

doc.add_heading("Qué puede hacer", level=1)
table([
    ["Capacidad", "Detalle"],
    ["Guardar credenciales", "Nombre, grupo, usuario, correo, clave, página web y notas."],
    ["Validar datos", "Revisa que el correo y la página web tengan un formato correcto."],
    ["Grupos", "Organiza por Trabajo, Bancos, VPN o los que quieras, y ve cada grupo por separado."],
    ["Buscar", "Por nombre, grupo, usuario, correo, web o notas, sin importar mayúsculas ni tildes."],
    ["Más usadas primero", "Aprende qué consultas más y lo pone arriba de la lista."],
    ["Copiar seguro", "Copia la clave y la borra del portapapeles a los 20 segundos. No queda en el historial de Windows (Win+V)."],
    ["Usuario y luego clave", "Copia el usuario y, al presionar Enter, la clave. Ideal para iniciar sesión."],
    ["Generar claves", "Crea claves fuertes al azar, con mayúsculas, números y símbolos."],
    ["Editar", "Cambia cualquier dato, incluido el nombre. Enter deja cada dato igual."],
    ["Historial de claves", "Guarda las 3 claves anteriores de cada credencial, por si un cambio falla."],
    ["Revisar mis claves", "Avisa de claves débiles, repetidas o con más de 180 días, y deja cambiarlas ahí mismo."],
    ["Importar del navegador", "Trae las claves guardadas en Chrome, Edge o Firefox (archivo .csv), sin repetir las que ya tienes, y ofrece borrar el archivo."],
    ["Respaldo con un clic", "Copia la bóveda y el archivo llave, juntos o en lugares distintos, a una carpeta con la fecha. Comprueba que la copia sea idéntica."],
    ["Mover mis archivos", "Cambia de carpeta la bóveda o el archivo llave. Comprueba la copia antes de borrar la vieja."],
    ["Espera tras fallar", "Cada intento fallido hace esperar más antes del siguiente: 5 s, 10 s, 20 s... hasta 5 minutos."],
    ["Colores de fondo", "6 fondos suaves para la vista: Crema (por defecto), Azul niebla, Gris perla, Verde salvia, Blanco y Oscuro. Ctrl+T cambia al siguiente, incluso al escribir la clave maestra, y se recuerda para la próxima vez."],
    ["Logo e ícono", "El conejo de UrbiKey aparece en colores al abrir y como ícono del .exe."],
    ["Código del celular", "Paso extra opcional con Google o Microsoft Authenticator. Se activa escaneando un QR y funciona sin internet."],
    ["Códigos de rescate", "8 códigos de un solo uso, en papel, para entrar si pierdes el celular."],
    ["Dónde guardar", "Eliges la carpeta de la bóveda y la del archivo llave, juntas o separadas."],
    ["Cierre automático", "Se cierra sola tras 5 minutos sin uso."],
    ["Guardado seguro", "Nunca deja el archivo a medias si se corta la luz y conserva una copia anterior, también cifrada."],
    ["Ayuda integrada", "Guía paso a paso: primera vez, día a día y qué hacer si algo falla."],
    ["Modo comandos", "Para usuarios técnicos: urbikey get correo, urbikey search banco, entre otros."],
], widths=[Cm(4.5), Cm(12)])

doc.add_heading("Cómo se protege", level=1)
for line in (
    "Clave maestra  +  Archivo llave (USB)",
    "↓  Argon2id (64 MB, 3 pasadas)",
    "Llave AES de 256 bits",
    "↓  AES-256-GCM",
    "urbi.keys (archivo cifrado)",
):
    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_after = Pt(2)
    r = p.add_run(line)
    r.font.name = "Consolas"
    r.font.size = Pt(10.5)
    if not line.startswith("↓"):
        r.bold = True
        r.font.color.rgb = BLUE
doc.add_paragraph()
bullet("", "La clave maestra nunca se guarda en el disco.")
bullet("", "El programa no guarda ningún secreto: ver cómo funciona por dentro no sirve para abrir una bóveda.")
bullet("", "Cada versión publicada trae su huella SHA-256 para comprobar que nadie cambió el programa.")

doc.add_heading("¿Qué es Argon2id?", level=1)
doc.add_paragraph(
    "Argon2id es el método que convierte tu clave maestra en la llave que abre la bóveda. "
    "Ganó en 2015 el Password Hashing Competition, un concurso abierto entre expertos en "
    "criptografía, y en 2021 quedó publicado como estándar en el RFC 9106."
)
doc.add_paragraph(
    "Su trabajo es hacer que adivinar tu clave sea muy caro. Un atacante que roba el archivo "
    "intentaría probar millones de claves por segundo. Argon2id lo impide de tres formas:"
)
bullet("Es lento a propósito. ", "Cada intento hace 3 pasadas de cálculo. Para ti es un momento al abrir; "
       "para quien prueba millones de claves es una eternidad.")
bullet("Usa mucha memoria. ", "Cada intento necesita 64 MB de memoria. Eso frena a las tarjetas gráficas "
       "y máquinas especiales que se usan para romper claves, porque no tienen memoria para muchos intentos a la vez.")
bullet("Usa un salt al azar. ", "Es un valor aleatorio que se guarda con la bóveda. Hace que la misma clave dé "
       "una llave distinta en cada bóveda, así no sirven las tablas de claves ya calculadas.")
doc.add_paragraph(
    "El nombre viene de sus dos variantes: Argon2i (resiste ataques que espían el equipo) y "
    "Argon2d (resiste ataques con tarjetas gráficas). La versión \"id\" mezcla las dos y es la "
    "recomendada para proteger claves."
)
table([
    ["", "Sin Argon2id", "Con Argon2id (UrbiKey)"],
    ["Costo de cada intento", "Casi nada", "3 pasadas y 64 MB de memoria"],
    ["Ataque con tarjeta gráfica", "Miles de millones de intentos", "Muy pocos intentos a la vez"],
    ["Misma clave en dos bóvedas", "La misma llave", "Llaves distintas (salt)"],
    ["Archivo llave", "No aplica", "Se mezcla como secreto extra"],
], widths=[Cm(4.5), Cm(5.5), Cm(6.5)])
doc.add_paragraph(
    "En UrbiKey, Argon2id recibe tu clave maestra, el salt y el archivo llave. "
    "Sale una llave de 256 bits, que AES-256-GCM usa para cifrar la bóveda. "
    "Esa llave nunca se guarda: se vuelve a calcular cada vez que abres."
)

doc.add_heading("¿Qué es AES-256-GCM?", level=1)
doc.add_paragraph(
    "AES-256-GCM es el método que cierra y abre la bóveda. Argon2id fabrica la llave; "
    "AES-256-GCM usa esa llave para convertir tus datos en un texto ilegible, y para volverlos "
    "a su forma original solo con la llave correcta."
)
doc.add_paragraph(
    "AES (Advanced Encryption Standard) es el estándar de cifrado elegido en 2001 por el NIST "
    "de Estados Unidos tras un concurso público mundial. Hoy lo usan bancos, gobiernos, "
    "WhatsApp, las conexiones HTTPS y el cifrado de discos de Windows (BitLocker). "
    "Los procesadores modernos lo traen incorporado, por eso es rápido."
)
doc.add_paragraph("Su nombre tiene tres partes:")
bullet("AES: ", "el algoritmo que mezcla los datos con la llave, en bloques de 16 bytes y varias rondas.")
bullet("256: ", "el tamaño de la llave en bits. Hay 2^256 llaves posibles, un número con 78 cifras. "
       "Probarlas todas no es posible ni con todas las computadoras del mundo juntas.")
bullet("GCM: ", "el modo de uso (Galois/Counter Mode). Además de cifrar, pone un sello de 16 bytes "
       "que detecta cualquier cambio en el archivo.")

doc.add_heading("El sello que detecta cambios", level=2)
doc.add_paragraph(
    "Cifrar solo esconde los datos. GCM además los firma. Al abrir, UrbiKey revisa el sello: "
    "si alguien cambió un solo byte del archivo, el sello no coincide y la bóveda no abre. "
    "Así nadie puede alterar tus claves a escondidas ni engañar al programa con un archivo falso."
)
doc.add_paragraph(
    "UrbiKey también sella la cabecera del archivo (versión, ajustes de Argon2id, salt y nonce). "
    "Si alguien la toca, por ejemplo para bajar la memoria de Argon2id y que sea más fácil de atacar, "
    "el archivo tampoco abre."
)

doc.add_heading("El nonce: un número nuevo cada vez", level=2)
doc.add_paragraph(
    "Cada vez que guardas, UrbiKey elige al azar un nonce de 12 bytes, un número que se usa una "
    "sola vez. Gracias a él, aunque guardes los mismos datos dos veces, el archivo cifrado sale "
    "distinto. Repetir un nonce con la misma llave es el error más grave en GCM, por eso UrbiKey "
    "nunca lo reutiliza."
)

table([
    ["Pieza", "Tamaño", "Para qué sirve"],
    ["Llave", "32 bytes (256 bits)", "Cierra y abre. Sale de Argon2id y nunca se guarda"],
    ["Nonce", "12 bytes", "Hace que cada guardado sea distinto"],
    ["Datos cifrados", "Variable", "Tus credenciales, ilegibles"],
    ["Sello (tag)", "16 bytes", "Detecta cualquier cambio"],
], widths=[Cm(3.5), Cm(4), Cm(9)])

doc.add_paragraph(
    "En resumen: Argon2id hace que adivinar tu clave sea muy caro, y AES-256-GCM hace que sin la "
    "llave el archivo sea imposible de leer o de cambiar sin que se note."
)

doc.add_heading("Para quién es", level=1)
doc.add_paragraph(
    "Para quien quiere tener el control de sus claves sin confiar en servicios de terceros: "
    "desarrolladores, equipos de soporte y cualquier persona con muchos accesos "
    "(VPN, bancos, servidores, correos)."
)

doc.add_heading("Ficha técnica", level=1)
table([
    ["Plataforma", "Windows 10 y 11"],
    ["Instalación", "Un solo archivo .exe de 11 MB, sin instalar nada más"],
    ["Tecnología", "C# / .NET 10"],
    ["Cifrado", "AES-256-GCM + Argon2id"],
    ["Doble factor", "TOTP (RFC 6238), compatible con Google y Microsoft Authenticator"],
    ["Pruebas", "106 pruebas automáticas"],
    ["Versión", "1.9.2"],
], header=False, widths=[Cm(4.5), Cm(12)])

doc.add_heading("Importante", level=2)
doc.add_paragraph(
    "Si pierdes la clave maestra o el archivo llave, nadie puede recuperar los datos. "
    "Esa es la prueba de que la bóveda está bien protegida. Guarda copias de respaldo "
    "de la bóveda y del archivo llave, cada una en un lugar distinto."
)

import os
os.makedirs(os.path.dirname(OUT), exist_ok=True)
doc.save(OUT)
print(OUT)
