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
                   [2] Guardar una nueva.
              6. Al terminar, elige [0] Salir.
                 Si dejas el menú quieto 5 minutos, se cierra solo.

            ----------------------------------------------
             SI ALGO FALLA
            ----------------------------------------------
              "No abre"                -> clave maestra mal escrita
                                          o archivo llave equivocado.
              "No encuentro el archivo
               llave"                  -> conecta el USB.
              "Código incorrecto"      -> revisa la hora del celular.
              Perdí el celular         -> donde pide el código del
                                          celular, escribe un código
                                          de rescate (los de papel).
                                          Cada uno sirve una vez.
              Fallé 3 veces            -> no se borra nada. Abre
                                          UrbiKey otra vez.

            ----------------------------------------------
             MUY IMPORTANTE
            ----------------------------------------------
              - Guarda copia de urbi.keys y del archivo llave,
                cada uno en un lugar distinto.
              - Si pierdes la clave maestra o el archivo llave,
                NADIE puede recuperar tus claves. Ni siquiera tú.
              - Nunca compartas tu clave maestra.
            """);
    }
}
