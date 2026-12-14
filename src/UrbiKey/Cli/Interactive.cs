using System.Runtime.Versioning;
using UrbiKey.Crypto;
using UrbiKey.Vault;

namespace UrbiKey.Cli;

/// <summary>Menú guiado. Se abre al hacer doble clic en urbikey.exe.</summary>
[SupportedOSPlatform("windows")]
public sealed class Interactive(AppConfig config)
{
    private const int MaxUnlockTries = 3;

    /// <summary>Lo que llega al presionar Ctrl+T. Una T sola ya no hace nada, para no cambiar el color sin querer.</summary>
    private const char CtrlT = '\u0014';

    public int Run()
    {
        if (!Console.IsOutputRedirected)
        {
            Console.Title = AppInfo.Title;
        }
        Theme.Apply(config.ThemeName);
        try
        {
            VaultSession? session = File.Exists(config.VaultPath) ? Welcome() : FirstTime();
            if (session is null)
            {
                return 0;
            }

            using (session)
            {
                MainMenu(session);
            }
            Clear();
            Console.WriteLine("Bóveda cerrada. ¡Hasta luego!");
            Thread.Sleep(1200);
            return 0;
        }
        catch (IdleTimeoutException ex)
        {
            // La bóveda ya se cerró (using) al subir la excepción. Se borra lo que quede en pantalla y en el portapapeles.
            IdleWatch.Stop();
            Actions.ClearClipboard();
            Clear();
            Console.WriteLine(ex.Message);
            IdleWatch.DrainInput();
            Pause();
            return 0;
        }
        finally
        {
            IdleWatch.Stop();
            Theme.Restore();
        }
    }

    /// <summary>Pasa al siguiente color y lo guarda. La pantalla se vuelve a dibujar sola, sin pausa.</summary>
    private void NextTheme()
    {
        var next = Theme.Next(config.ThemeName);
        config.ThemeName = next.Id;
        config.Save();
        Theme.Apply(next.Id);
    }

    // ---------- primera vez ----------

    private VaultSession? FirstTime()
    {
        Clear();
        ConsoleLogo.Print();
        Banner();
        Console.WriteLine("""
            ¡Bienvenido! Parece que es la primera vez.

            UrbiKey guarda tus claves en un archivo cifrado en este PC.
            Para abrirlo vas a necesitar DOS cosas:

              1. Una clave maestra -> la que solo tú sabes.
              2. Un archivo llave  -> mejor en un USB.

            Te voy a guiar en 3 pasos:
              Paso 1: elegir dónde guardar la bóveda.
              Paso 2: elegir dónde guardar el archivo llave.
              Paso 3: crear tu clave maestra.

            En cada lugar que elijas se crea una carpeta UrbiKey.

            """);

        if (!ConsoleIO.Confirm("¿Empezamos?"))
        {
            Console.WriteLine("Cuando quieras, vuelve a abrir urbikey.exe.");
            Pause();
            return null;
        }

        VaultSession session;
        try
        {
            Clear();
            Banner();
            Console.WriteLine("PASO 1 de 3: bóveda (el archivo con tus claves cifradas)\n");
            var vaultDir = ChooseVaultFolder();
            config.VaultPath = Path.Combine(vaultDir, AppConfig.VaultFileName);

            Clear();
            Banner();
            Console.WriteLine("PASO 2 de 3: archivo llave (la segunda llave para abrir)\n");
            Console.WriteLine($"Tu bóveda va en: {vaultDir}\n");
            var keyfilePath = ChooseKeyfile(vaultDir);

            Clear();
            Banner();
            Console.WriteLine("PASO 3 de 3: clave maestra\n");
            Console.WriteLine($"  Bóveda:        {config.VaultPath}");
            Console.WriteLine($"  Archivo llave: {keyfilePath ?? "(no usa)"}\n");
            Console.WriteLine("Elige una frase larga que recuerdes. Ejemplo: MiPerro-Come-3-Arepas!");
            Console.WriteLine("No se ve mientras escribes (salen asteriscos). Es normal.\n");

            session = Actions.CreateVault(config, keyfilePath);
        }
        catch (CancelledException)
        {
            // "0. Salir" o Enter en algún paso: la bóveda no se creó ni se guardó la configuración.
            Console.WriteLine("\nNo se creó la bóveda. Cuando quieras, vuelve a abrir urbikey.exe.");
            Pause();
            return null;
        }

        try
        {
            Console.WriteLine("""

                Ya estás dentro. Desde el menú puedes guardar tu primera clave.

                ¿Tienes muchas claves en Excel o en el navegador? Puedes cargarlas
                desde un archivo CSV (también está en la opción 8 del menú).
                """);
            var answer = ConsoleIO.ReadOptional("Escribe C y Enter para cargarlas ahora, o solo Enter para ir al menú: ");
            if (string.Equals(answer, "c", StringComparison.OrdinalIgnoreCase))
            {
                ImportRightAway(session);
            }
        }
        catch
        {
            session.Dispose(); // p. ej. 5 minutos sin uso aquí: no dejar la llave en memoria
            throw;
        }
        return session;
    }

    /// <summary>Primera vez: importar desde un CSV antes de ver el menú.</summary>
    private static void ImportRightAway(VaultSession session)
    {
        Clear();
        Banner();
        try
        {
            Tools.ImportCsv(session);
        }
        catch (CancelledException)
        {
            return; // "0. Volver" o Enter: directo al menú
        }
        catch (UrbiException ex)
        {
            Console.WriteLine($"\nError: {ex.Message}");
        }
        Pause();
    }

    /// <summary>Paso 1: carpeta de la bóveda. Siempre termina en ...\UrbiKey.</summary>
    private static string ChooseVaultFolder()
    {
        var suggested = AppConfig.DefaultDataDir;
        // Si Documentos se sube a la nube, la sugerida ya es la carpeta de usuario (ver AppConfig.DefaultDataDir).
        var suggestedLabel = AppConfig.DocumentsCloud is { } cloud && CloudFolders.ServiceFor(suggested) is null
            ? $"En tu carpeta de usuario: {suggested}  <- recomendado (Documentos se sube a {cloud})"
            : $"En Documentos: {suggested}  <- recomendado";
        var options = new List<(string Label, Func<string> Pick)>
        {
            (suggestedLabel, () => suggested),
            ("En otra carpeta que yo escribo", () => AskFolder("D:\\Respaldos", "salir")),
        };
        var folder = Choose("¿Dónde guardo la bóveda?", options, "Salir");

        while (File.Exists(Path.Combine(folder, AppConfig.VaultFileName)))
        {
            Console.WriteLine($"\nYa hay una bóveda en {folder}. No la toco. Elige otra carpeta.");
            folder = AskFolder("D:\\Respaldos", "salir");
        }
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Paso 2: archivo llave. Puede ir junto a la bóveda o en otro lugar (ideal un USB).</summary>
    private static string? ChooseKeyfile(string vaultDir)
    {
        var usbs = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Removable && d.IsReady)
            .ToList();

        var options = new List<(string Label, Func<string?> Pick)>();
        foreach (var usb in usbs)
        {
            var dir = AppConfig.UrbiKeyFolder(usb.RootDirectory.FullName);
            var label = string.IsNullOrWhiteSpace(usb.VolumeLabel) ? usb.Name : $"{usb.Name} ({usb.VolumeLabel})";
            options.Add(($"En el USB {label}: {dir}  <- recomendado", () => dir));
        }
        var sameFolderNote = CloudFolders.ServiceFor(vaultDir) is { } vaultCloud
            ? $"menos seguro: los dos se suben a {vaultCloud}"
            : "menos seguro";
        options.Add(($"En la misma carpeta de la bóveda: {vaultDir}  <- {sameFolderNote}", () => vaultDir));
        options.Add(("En otra carpeta que yo escribo", () => AskFolder("E:\\", "salir")));
        options.Add(("Sin archivo llave, solo clave maestra  <- no recomendado", () => null));

        if (usbs.Count == 0)
        {
            Console.WriteLine("No veo ningún USB conectado. Si tienes uno, conéctalo y abre UrbiKey otra vez.\n");
        }
        var folder = Choose("¿Dónde guardo el archivo llave?", options, "Salir");
        if (folder is null)
        {
            return null;
        }
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, AppConfig.KeyfileFileName);
    }

    /// <summary>
    /// Lista numerada. Siempre tiene "0. Volver": 0 o Enter lanzan <see cref="CancelledException"/>
    /// (quien llama todavía no cambió nada). back cambia la palabra, p. ej. "Salir" en la primera vez.
    /// </summary>
    internal static T Choose<T>(string question, List<(string Label, Func<T> Pick)> options, string back = "Volver")
    {
        Console.WriteLine(question);
        for (var i = 0; i < options.Count; i++)
        {
            Console.WriteLine($"  {i + 1}. {options[i].Label}");
        }
        Console.WriteLine($"  0. {back}");
        var word = back.ToLowerInvariant();
        while (true)
        {
            var answer = ConsoleIO.ReadOptional($"\nEscribe el número (0 o Enter = {word}): ");
            if (answer is null or "0")
            {
                throw new CancelledException();
            }
            if (int.TryParse(answer, out var n) && n >= 1 && n <= options.Count)
            {
                return options[n - 1].Pick();
            }
            Console.WriteLine($"Número no válido. Elige entre 1 y {options.Count}, o 0 para {word}.");
        }
    }

    /// <summary>Pide una carpeta y le agrega \UrbiKey. Enter solo = volver (<see cref="CancelledException"/>).</summary>
    internal static string AskFolder(string example, string back = "volver")
    {
        while (true)
        {
            var path = ConsoleIO.ReadOptional($"Carpeta (ej. {example}). Adentro se crea la carpeta UrbiKey (Enter = {back}): ");
            if (path is null)
            {
                throw new CancelledException();
            }
            try
            {
                var folder = AppConfig.UrbiKeyFolder(path);
                if (CloudFolders.ServiceFor(folder) is { } service
                    && !ConsoleIO.Confirm($"Ojo: esa carpeta se sincroniza con {service}. Lo que guardes ahí se sube a la nube.\n¿Usarla igual?"))
                {
                    continue;
                }
                Console.WriteLine($"Se usará: {folder}");
                return folder;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                Console.WriteLine("Esa ruta no es válida. Intenta otra.");
            }
        }
    }

    // ---------- abrir ----------

    private VaultSession? Welcome()
    {
        for (var attempt = 1; attempt <= MaxUnlockTries; attempt++)
        {
            Clear();
            ConsoleLogo.Print();
            Banner();
            Console.WriteLine($"Bóveda: {config.VaultPath}\n");
            Console.WriteLine("Hola de nuevo. Para abrir tu bóveda:");
            if (config.KeyfilePath is not null)
            {
                var ready = File.Exists(config.KeyfilePath);
                Console.WriteLine($"  1. Archivo llave: {config.KeyfilePath} {(ready ? "[OK]" : "[NO LO VEO, conecta el USB]")}");
                Console.WriteLine("  2. Escribe tu clave maestra.");
            }
            else
            {
                Console.WriteLine("  1. Escribe tu clave maestra.");
            }
            Console.WriteLine("  (¿Dudas? Escribe ? y Enter para ver la guía. Ctrl+T cambia el color de fondo)\n");

            if (config.KeyfilePath is { } keyfilePath && !File.Exists(keyfilePath) && TriedBackupKeyfile())
            {
                attempt--; // buscar el archivo llave no gasta un intento
                continue;
            }

            UnlockGuard.WaitIfLocked(config);
            var password = ConsoleIO.ReadSecret("Clave maestra: ", allowCtrlT: true);
            if (password is [ConsoleIO.CtrlTMarker])
            {
                NextTheme();
                attempt--; // cambiar el color no gasta un intento
                continue;
            }
            if (password.Length == 0)
            {
                Console.WriteLine("No escribiste nada. Escribe tu clave maestra y presiona Enter.");
                Pause();
                attempt--; // Enter vacío no gasta un intento
                continue;
            }
            if (password is [(byte)'?'])
            {
                Clear();
                Guia.Print();
                Pause();
                attempt--; // ver la guía no gasta un intento
                continue;
            }

            try
            {
                return Actions.Unlock(config, password);
            }
            catch (UrbiException ex)
            {
                Console.WriteLine();
                Console.WriteLine(ex.Message);
                Console.WriteLine(attempt < MaxUnlockTries ? $"Intento {attempt} de {MaxUnlockTries}." : "Se acabaron los intentos.");
                Pause();
            }
        }
        return null;
    }

    /// <summary>
    /// Falta el archivo llave. Enter = sigue (por si ya conectaste el USB). Una ruta = un respaldo de la llave,
    /// que se usa solo esta vez: la configuración no cambia. Devuelve true si escribió una ruta.
    /// </summary>
    private bool TriedBackupKeyfile()
    {
        var answer = ConsoleIO.ReadOptional("Conecta el USB y presiona Enter, o escribe (o arrastra aquí) tu respaldo del archivo llave: ");
        if (answer is null)
        {
            return false;
        }
        string path;
        try
        {
            var given = answer.Trim('"');
            path = Path.GetFullPath(Directory.Exists(given) ? Path.Combine(given, AppConfig.KeyfileFileName) : given);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            path = "";
        }
        if (!File.Exists(path))
        {
            Console.WriteLine("No encuentro ese archivo. Revisa la ruta.");
            Pause();
            return true;
        }
        config.UseForThisRun(null, path);
        Console.WriteLine("Uso ese archivo llave solo esta vez. Si perdiste el USB, al entrar elige L. Archivo llave nuevo.");
        Pause();
        return true;
    }

    // ---------- menú ----------

    private void MainMenu(VaultSession session)
    {
        while (true)
        {
            Clear();
            Banner();
            var count = session.Data.Entries.Count;
            var totp = session.Data.TotpSecret is null ? "apagado" : "activo";
            Console.WriteLine($"Bóveda abierta | {count} credencial(es) | código del celular: {totp} | fondo: {Theme.Current.Label}");
            if (session.Data.TotpSecret is not null && session.Data.RecoveryCodeHashes.Count <= 2)
            {
                Console.WriteLine($"¡Ojo! Te quedan {session.Data.RecoveryCodeHashes.Count} códigos de rescate. Crea nuevos en la opción 4.");
            }
            if (CloudFolders.Warning(session.Path, session.UsesKeyfile ? config.KeyfilePath : null) is { } cloudWarning)
            {
                Console.WriteLine(cloudWarning);
            }
            var top = session.Data.Ordered().Where(e => e.UseCount > 0).Take(3).ToList();
            if (top.Count > 0)
            {
                Console.WriteLine($"Más usadas: {string.Join(", ", top.Select(e => $"{e.Name} ({e.UseCount})"))}");
            }
            Console.WriteLine();
            Console.WriteLine("""
                  1. Mis credenciales (buscar, copiar, ver, cambiar, borrar)
                  2. Guardar una credencial nueva
                  3. Generar una clave segura
                  4. Código del celular (activar o apagar)
                  5. Cambiar mi clave maestra
                  6. Revisar mis claves (débiles, repetidas, viejas)
                  7. Ver por grupo
                  8. Importar claves desde un archivo CSV (Excel o navegador)
                  9. Hacer un respaldo
                  M. Mover mis archivos
                  L. Archivo llave nuevo (si perdiste el USB)
                  Ctrl+T. Cambiar color de fondo
                  G. Guía: cómo funciona
                  0. Salir
                """);
            Console.Write("Elige una opción: ");

            var key = ReadMenuKey(); // a los 5 minutos sin uso lanza IdleTimeoutException (la atrapa Run)
            Console.WriteLine(key == CtrlT ? "Ctrl+T" : key.ToString());
            Console.WriteLine();

            if (key == '0')
            {
                return;
            }

            try
            {
                if (!Handle(session, char.ToUpperInvariant(key)))
                {
                    continue;
                }
            }
            catch (CancelledException)
            {
                continue; // "0. Volver" o Enter: directo al menú, sin "Presiona Enter"
            }
            catch (UrbiException ex)
            {
                Console.WriteLine($"\nError: {ex.Message}");
            }
            Pause();
        }
    }

    /// <summary>Devuelve false si no hay que pausar (tecla no válida).</summary>
    private bool Handle(VaultSession session, char key)
    {
        switch (key)
        {
            case '1':
                if (PickEntry(session) is { } chosen)
                {
                    EntryMenu(session, chosen);
                }
                return true;
            case '2':
                AddNew(session);
                return true;
            case '3':
                GenerateOnly();
                return true;
            case '4':
                ToggleTotp(session);
                return true;
            case '5':
                Console.WriteLine("Vas a cambiar tu clave maestra.");
                if (ConsoleIO.Confirm("¿Seguro?"))
                {
                    Actions.ChangePassword(session, config);
                }
                return true;
            case '6':
                Tools.Review(session);
                return true;
            case '7':
                BrowseByCategory(session);
                return true;
            case '8':
                Tools.ImportCsv(session);
                return true;
            case '9':
                Tools.Backup(session, config);
                return true;
            case 'M':
                Tools.MoveFiles(session, config);
                return true;
            case 'L':
                Tools.NewKeyfile(session, config);
                return true;
            case CtrlT:
                NextTheme();
                return false; // vuelve directo al menú, sin "Presiona Enter"
            case 'G':
            case '?':
                Clear();
                Guia.Print();
                return true;
            default:
                return false;
        }
    }

    private static void BrowseByCategory(VaultSession session)
    {
        var categories = session.Data.Categories();
        if (categories.Count == 0)
        {
            Console.WriteLine("Aún no tienes grupos. Ponle uno a una credencial al guardarla o cambiarla.");
            return;
        }

        var options = categories
            .Select(c => ($"{c} ({session.Data.InCategory(c).Count})", (Func<string?>)(() => c)))
            .ToList();
        var withoutGroup = session.Data.InCategory(null).Count;
        if (withoutGroup > 0)
        {
            options.Add(($"Sin grupo ({withoutGroup})", () => null));
        }
        var chosen = Choose("¿Qué grupo?", options);
        Console.WriteLine();
        if (PickEntry(session, session.Data.InCategory(chosen)) is { } entry)
        {
            EntryMenu(session, entry);
        }
    }

    private static void AddNew(VaultSession session)
    {
        Console.WriteLine("Guardar una credencial");
        Console.WriteLine("Ejemplo de nombre: correo, banco, github\n");
        var name = ConsoleIO.ReadOptional("Nombre: ");
        if (name is null)
        {
            Console.WriteLine("Sin nombre. Cancelado.");
            return;
        }

        Actions.AddEntry(session, name, null, askHow: true);
    }

    private static void GenerateOnly()
    {
        var raw = ConsoleIO.ReadOptional("¿Cuántos caracteres? [Enter = 24]: ");
        var length = int.TryParse(raw, out var n) ? n : 24;
        Actions.CopyWithTimeout(PasswordGenerator.Generate(length), "Clave");
    }

    private static void ToggleTotp(VaultSession session)
    {
        if (session.Data.TotpSecret is null)
        {
            Console.WriteLine("El código del celular es un paso extra al abrir UrbiKey.");
            Console.WriteLine("Necesitas Google Authenticator o Microsoft Authenticator.\n");
            if (ConsoleIO.Confirm("¿Activarlo?"))
            {
                Actions.TotpOn(session);
            }
            return;
        }

        Console.WriteLine($"El código del celular está activo. Códigos de rescate sin usar: {session.Data.RecoveryCodeHashes.Count}.\n");
        Console.WriteLine("  1. Crear códigos de rescate nuevos (los viejos dejan de servir)");
        Console.WriteLine("  2. Apagar el código del celular");
        Console.WriteLine("  0. Volver");
        switch (ConsoleIO.ReadOptional("\nEscribe el número: "))
        {
            case "1":
                Actions.ShowRecoveryCodes(Actions.ReplaceRecoveryCodes(session));
                Console.WriteLine("Códigos de rescate nuevos listos.");
                break;
            case "2":
                if (ConsoleIO.Confirm("¿Apagar el código del celular?"))
                {
                    Actions.TotpOff(session);
                }
                break;
            default:
                Console.WriteLine("Sin cambios.");
                break;
        }
    }

    private const int ListLimit = 10;

    /// <summary>
    /// Elige una credencial: muestra las 10 más usadas y acepta número, nombre o texto a buscar.
    /// Un número fuera de la lista es un error (no se busca como texto).
    /// Si la búsqueda da una sola, la toma; si da varias, muestra solo esas.
    /// </summary>
    private static Entry? PickEntry(VaultSession session, List<Entry>? start = null)
    {
        if (session.Data.Entries.Count == 0)
        {
            Console.WriteLine("Tu bóveda está vacía. Usa la opción 2 para guardar una.");
            return null;
        }

        var shown = start ?? session.Data.Ordered();
        while (true)
        {
            Actions.ListEntries(shown, ListLimit);
            var answer = ConsoleIO.ReadOptional("\nElige: número, nombre o texto a buscar (Enter = volver): ");
            if (answer is null)
            {
                return null;
            }

            var visible = Math.Min(shown.Count, ListLimit);
            if (int.TryParse(answer, out var n) && n >= 1 && n <= visible)
            {
                return shown[n - 1];
            }
            if (session.Data.Find(answer) is { } exact)
            {
                return exact;
            }
            if (answer.All(char.IsAsciiDigit))
            {
                Console.WriteLine(visible == 1
                    ? $"\nNo existe el número {answer}. Solo está el 1.\n"
                    : $"\nNo existe el número {answer}. Elige entre 1 y {visible}.\n");
                continue;
            }

            var matches = session.Data.Search(answer);
            Console.WriteLine();
            switch (matches.Count)
            {
                case 0:
                    Console.WriteLine($"No encontré nada con '{answer}'. Intenta con otra palabra.\n");
                    shown = session.Data.Ordered();
                    break;
                case 1:
                    Console.WriteLine($"Encontré: {matches[0].Name}");
                    return matches[0];
                default:
                    Console.WriteLine($"Encontré {matches.Count} con '{answer}':");
                    shown = matches;
                    break;
            }
        }
    }

    /// <summary>Qué hacer con la credencial elegida.</summary>
    private static void EntryMenu(VaultSession session, Entry entry)
    {
        Clear();
        Banner();
        Actions.PrintEntry(entry);
        Console.WriteLine("""

              1. Copiar la clave
              2. Copiar el usuario
              3. Copiar el usuario y luego la clave
              4. Ver la clave en pantalla
              5. Cambiar sus datos
              6. Ver claves anteriores
              7. Borrarla
              0. Volver
            """);
        Console.Write("¿Qué quieres hacer? ");
        var key = ReadMenuKey();
        Console.WriteLine(key);
        Console.WriteLine();

        switch (key)
        {
            case '1':
                Actions.RecordUse(session, entry);
                Actions.CopyWithTimeout(entry.Secret, "Clave");
                break;
            case '2':
                if (entry.User is null)
                {
                    Console.WriteLine("Esta credencial no tiene usuario. Puedes ponerle uno con la opción 5.");
                    break;
                }
                Actions.RecordUse(session, entry);
                Actions.CopyWithTimeout(entry.User, "Usuario");
                break;
            case '3':
                Actions.RecordUse(session, entry);
                Actions.CopyUserThenSecret(entry);
                break;
            case '4':
                Actions.RecordUse(session, entry);
                Console.WriteLine($"Clave: {entry.Secret}");
                Console.WriteLine("\n(Se borra de la pantalla al volver al menú)");
                break;
            case '5':
                Actions.EditEntry(session, entry);
                break;
            case '6':
                Actions.ShowHistory(entry);
                break;
            case '7':
                Actions.RemoveEntry(session, entry);
                break;
            default:
                Console.WriteLine("Sin cambios.");
                break;
        }
    }



    // ---------- utilidades de pantalla ----------

    /// <summary>Espera una tecla. Con la bóveda abierta, a los 5 minutos sin uso lanza IdleTimeoutException.</summary>
    private static char ReadMenuKey()
    {
        if (Console.IsInputRedirected)
        {
            var line = Console.ReadLine();
            IdleWatch.AfterInput();
            return string.IsNullOrEmpty(line) ? '0' : line.Trim().TrimStart('\uFEFF')[0];
        }

        while (true)
        {
            IdleWatch.ThrowIfExpired();
            if (Console.KeyAvailable)
            {
                var key = Console.ReadKey(intercept: true).KeyChar;
                IdleWatch.AfterInput();
                return key;
            }
            Thread.Sleep(100);
        }
    }

    private static void Banner()
    {
        var text = $"{AppInfo.Title} · tu bóveda de claves";
        var line = new string('═', text.Length + 6);
        Console.WriteLine($"╔{line}╗");
        Console.WriteLine($"║   {text}   ║");
        Console.WriteLine($"╚{line}╝");
        Console.WriteLine();
    }

    private static void Clear()
    {
        if (!Console.IsOutputRedirected)
        {
            Theme.Clear();
        }
    }

    public static void Pause()
    {
        Console.Write("\nPresiona Enter para continuar...");
        ConsoleIO.WaitForEnter(); // con la bóveda abierta no espera para siempre: ver IdleWatch
    }
}
