namespace UrbiKey.Cli;

/// <summary>Explicación paso a paso para el usuario final.</summary>
public static class Guia
{
    public static void Print()
    {
        Console.WriteLine("""
            ==============================================
             CÓMO FUNCIONA URBIKEY
            ==============================================

            UrbiKey guarda tus claves en un archivo cifrado en tu PC.
            Nada sale a internet.

            Para abrirlo necesitas DOS cosas:
              1. Tu clave maestra  -> la que solo tú sabes.
              2. Tu archivo llave  -> un archivo, mejor en un USB.
            Si falta una de las dos, el archivo no abre.

            ----------------------------------------------
             LA PRIMERA VEZ
            ----------------------------------------------
              1. Conecta un USB (recomendado).
              2. Haz doble clic en urbikey.exe.
              3. Elige dónde guardar el archivo llave (el USB).
              4. Crea tu clave maestra. Mínimo 12 caracteres.
                 Escríbela dos veces.
              5. Listo. Ya estás dentro del menú.
              6. Opcional: activa el código del celular
                 (opción 4). Escaneas un QR con Google o
                 Microsoft Authenticator.

            ----------------------------------------------
             EL DÍA A DÍA
            ----------------------------------------------
              1. Conecta el USB con el archivo llave.
              2. Haz doble clic en urbikey.exe.
              3. Escribe tu clave maestra.
              4. Si lo activaste, escribe el código del celular.
              5. En el menú:
                   [1] Mis credenciales -> elige una por número
                       o escribe parte del nombre para buscar.
                       Luego [1] Copiar la clave -> pégala con Ctrl+V.
                       Se borra sola a los 20 segundos.
                       Las que más usas salen primero.
                       [3] Copia el usuario y, con Enter, la clave.
                       [6] Ve claves anteriores (las últimas 3).
                   [2] Guardar una nueva. Puedes ponerle un grupo
                       (Trabajo, Bancos, VPN...).
              6. Al terminar, elige [0] Salir.
              ¿Te arrepentiste? En cualquier lista escribe 0
              (o Enter solo) para volver al menú sin guardar.

            ----------------------------------------------
             CUIDAR TUS CLAVES
            ----------------------------------------------
              [6] Revisar mis claves -> avisa de claves débiles,
                  repetidas o de más de 180 días.
              [7] Ver por grupo.
              [8] Importar desde un CSV -> carga muchas claves
                  de una vez: de la plantilla de UrbiKey (la
                  llenas en Excel) o del navegador (Chrome, Edge,
                  Firefox). Al importar, BORRA el archivo por
                  completo: tiene tus claves sin cifrar.
              [9] Hacer un respaldo -> copia la bóveda y el
                  archivo llave a un USB, con la fecha.
              [M] Mover mis archivos -> cambia de carpeta la
                  bóveda o el archivo llave sin perder nada.
              [L] Archivo llave nuevo -> si perdiste el USB o
                  alguien pudo copiar tu archivo llave. La
                  llave vieja deja de abrir tu bóveda.
                 Si lo dejas quieto 5 minutos, en cualquier
                 pantalla, se cierra solo y borra la pantalla.

            ----------------------------------------------
             SI ALGO FALLA
            ----------------------------------------------
              "No abre"                -> clave maestra mal escrita
                                          o archivo llave equivocado.
              "No encuentro el archivo
               llave"                  -> conecta el USB.
              Perdí el USB            -> al abrir, escribe dónde
                                          está tu respaldo del
                                          archivo llave. Luego usa
                                          [L] para crear uno nuevo.
              "Código incorrecto"      -> revisa la hora del celular.
              "Ese código ya se usó"   -> cada código del celular
                                          sirve una vez: espera el
                                          siguiente (cambia cada 30 s).
              Perdí el celular        -> donde pide el código del
                                          celular, escribe un código
                                          de rescate (los de papel).
                                          Cada uno sirve una vez.
              "No importé nada"        -> el CSV tiene filas con
                                          problemas (te dice cuáles).
                                          Corrígelas y vuelve a
                                          intentar: el archivo no
                                          se tocó.
              "Está abierto en otro
               programa"               -> cierra Excel y reintenta.
              Fallé varias veces       -> no se borra nada. Cada
                                          fallo hace esperar más
                                          (5 s, 10 s, 20 s... hasta
                                          5 min) antes de reintentar.

            ----------------------------------------------
             MUY IMPORTANTE
            ----------------------------------------------
              - Guarda copia de urbi.keys y del archivo llave,
                cada uno en un lugar distinto.
              - No los dejes en OneDrive, Dropbox o Google
                Drive: se suben a la nube. UrbiKey te avisa.
              - Un archivo CSV con claves no está cifrado.
                Créalo fuera de la nube, cierra Excel antes de
                importar y borra cualquier copia que hayas hecho.
              - Si cambias la clave maestra, los respaldos
                viejos siguen abriendo con la clave VIEJA:
                haz uno nuevo y borra los viejos.
              - Si pierdes la clave maestra o el archivo llave,
                NADIE puede recuperar tus claves. Ni siquiera tú.
              - Nunca compartas tu clave maestra.
            """);
    }
}
