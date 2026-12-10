using System.Runtime.Versioning;
using UrbiKey.Crypto;
using UrbiKey.Vault;

namespace UrbiKey.Cli;

/// <summary>Menú guiado. Se abre al hacer doble clic en urbikey.exe.</summary>
[SupportedOSPlatform("windows")]
public sealed class Interactive(AppConfig config)
{
    private static readonly TimeSpan IdleLock = TimeSpan.FromMinutes(5);
    private const int MaxUnlockTries = 3;

    public int Run()
    {
        if (!Console.IsOutputRedirected)
        {
            Console.Title = AppInfo.Title;
        }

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

    // ---------- primera vez ----------

    private VaultSession? FirstTime()
    {
        Clear();
        Banner();
        Console.WriteLine("""
            ¡Bienvenido! Parece que es la primera vez.

            UrbiKey guarda tus claves en un archivo cifrado en este PC.
            Para abrirlo vas a necesitar DOS cosas:

              1. Una clave maestra -> la que solo tú sabes.
              2. Un archivo llave  -> mejor en un USB.

            Te voy a guiar en 2 pasos:
              Paso 1: elegir dónde guardar el archivo llave.
              Paso 2: crear tu clave maestra.

            """);

        if (!ConsoleIO.Confirm("¿Empezamos?"))
        {
            Console.WriteLine("Cuando quieras, vuelve a abrir urbikey.exe.");
            Pause();
            return null;
        }

        Clear();
        Banner();
        Console.WriteLine("PASO 1 de 2: archivo llave\n");
        var keyfilePath = ChooseKeyfile();

        Clear();
        Banner();
        Console.WriteLine("PASO 2 de 2: clave maestra\n");
        Console.WriteLine("Elige una frase larga que recuerdes. Ejemplo: MiPerro-Come-3-Arepas!");
        Console.WriteLine("No se ve mientras escribes (salen asteriscos). Es normal.\n");

        var session = Actions.CreateVault(config, keyfilePath);
        Console.WriteLine();
        Console.WriteLine("Ya estás dentro. Desde el menú puedes guardar tu primera clave.");
        Pause();
        return session;
    }

    private static string? ChooseKeyfile()
    {
        var usbs = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Removable && d.IsReady)
            .ToList();

        var options = new List<(string Label, Func<string?> Pick)>();
        foreach (var usb in usbs)
        {
            var path = Path.Combine(usb.RootDirectory.FullName, "urbi.keyfile");
            var label = string.IsNullOrWhiteSpace(usb.VolumeLabel) ? usb.Name : $"{usb.Name} ({usb.VolumeLabel})";
            options.Add(($"En el USB {label}  <- recomendado", () => path));
        }
        options.Add(($"En este PC ({AppConfig.DefaultKeyfilePath})  <- menos seguro", () => AppConfig.DefaultKeyfilePath));
        options.Add(("En otra carpeta que yo escribo", AskPath));
        options.Add(("Sin archivo llave, solo clave maestra  <- no recomendado", () => null));

        if (usbs.Count == 0)
        {
            Console.WriteLine("No veo ningún USB conectado. Si tienes uno, conéctalo y abre UrbiKey otra vez.\n");
        }
        Console.WriteLine("¿Dónde guardo el archivo llave?");
        for (var i = 0; i < options.Count; i++)
        {
            Console.WriteLine($"  {i + 1}. {options[i].Label}");
        }

        while (true)
        {
            var answer = ConsoleIO.ReadOptional("\nEscribe el número: ");
            if (int.TryParse(answer, out var n) && n >= 1 && n <= options.Count)
            {
                var chosen = options[n - 1].Pick();
                return chosen is null ? null : Path.GetFullPath(chosen);
            }
            Console.WriteLine("Número no válido.");
        }
    }

    private static string AskPath()
    {
        while (true)
        {
            var path = ConsoleIO.ReadOptional("Ruta completa, ej. D:\\llaves\\urbi.keyfile: ");
            if (path is not null)
            {
                return path;
            }
        }
    }

    // ---------- abrir ----------

    private VaultSession? Welcome()
    {
        for (var attempt = 1; attempt <= MaxUnlockTries; attempt++)
        {
            Clear();
            Banner();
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
            Console.WriteLine("  (¿Dudas? Escribe ? y Enter para ver la guía)\n");

            var password = ConsoleIO.ReadSecret("Clave maestra: ");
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

    // ---------- menú ----------

    private void MainMenu(VaultSession session)
    {
        while (true)
        {
            Clear();
            Banner();
            var count = session.Data.Entries.Count;
            var totp = session.Data.TotpSecret is null ? "apagado" : "activo";
            Console.WriteLine($"Bóveda abierta | {count} credencial(es) | código del celular: {totp}");
            var top = session.Data.Ordered().Where(e => e.UseCount > 0).Take(3).ToList();
            if (top.Count > 0)
            {
                Console.WriteLine($"Más usadas: {string.Join(", ", top.Select(e => $"{e.Name} ({e.UseCount})"))}");
            }
            Console.WriteLine();
            Console.WriteLine("""
                  1. Ver o buscar mis credenciales
                  2. Copiar una clave
                  3. Copiar un usuario
                  4. Ver una clave en pantalla
                  5. Guardar una credencial nueva (o cambiar una)
                  6. Borrar una credencial
                  7. Generar una clave segura
                  8. Código del celular (activar o apagar)
                  9. Cambiar mi clave maestra
                  G. Guía: cómo funciona
                  0. Salir
                """);
            Console.Write("Elige una opción: ");

            var key = ReadMenuKey();
            if (key is null)
            {
                Clear();
                Console.WriteLine("Bóveda cerrada por 5 minutos sin uso.");
                Pause();
                return;
            }
            Console.WriteLine(key);
            Console.WriteLine();

            if (key == '0')
            {
                return;
            }

            try
            {
                if (!Handle(session, char.ToUpperInvariant(key.Value)))
                {
                    continue;
                }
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
                Browse(session);
                return true;
            case '2':
                if (PickEntry(session, "copiar la clave") is { } toCopy)
                {
                    Actions.RecordUse(session, toCopy);
                    Actions.CopyWithTimeout(toCopy.Secret, "Clave");
                }
                return true;
            case '3':
                if (PickEntry(session, "copiar el usuario") is { } withUser)
                {
                    if (withUser.User is null)
                    {
                        Console.WriteLine("Esa credencial no tiene usuario.");
                    }
                    else
                    {
                        Actions.RecordUse(session, withUser);
                        Actions.CopyWithTimeout(withUser.User, "Usuario");
                    }
                }
                return true;
            case '4':
                if (PickEntry(session, "ver") is { } toShow)
                {
                    Actions.RecordUse(session, toShow);
                    Console.WriteLine();
                    Actions.PrintEntry(toShow);
                    Console.WriteLine($"Clave:   {toShow.Secret}");
                    Console.WriteLine("\n(Se borra de la pantalla al volver al menú)");
                }
                return true;
            case '5':
                AddNew(session);
                return true;
            case '6':
                if (PickEntry(session, "borrar") is { } toRemove)
                {
                    Actions.RemoveEntry(session, toRemove);
                }
                return true;
            case '7':
                GenerateOnly();
                return true;
            case '8':
                ToggleTotp(session);
                return true;
            case '9':
                Console.WriteLine("Vas a cambiar tu clave maestra.");
                if (ConsoleIO.Confirm("¿Seguro?"))
                {
                    Actions.ChangePassword(session, config);
                }
                return true;
            case 'G':
            case '?':
                Clear();
                Guia.Print();
                return true;
            default:
                return false;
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

        Console.WriteLine("\n¿La clave?");
        Console.WriteLine("  1. La escribo yo");
        Console.WriteLine("  2. Créala tú al azar (24 caracteres)");
        var how = ConsoleIO.ReadOptional("Escribe el número: ");
        int? gen = how == "2" ? 24 : null;
        Actions.AddEntry(session, name, gen);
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

        if (ConsoleIO.Confirm("El código del celular está activo. ¿Apagarlo?"))
        {
            Actions.TotpOff(session);
        }
    }

    private const int ListLimit = 10;

    /// <summary>Opción 1: ver todas o filtrar por texto.</summary>
    private static void Browse(VaultSession session)
    {
        if (session.Data.Entries.Count == 0)
        {
            Console.WriteLine("Tu bóveda está vacía. Usa la opción 5 para guardar una.");
            return;
        }

        var text = ConsoleIO.ReadOptional("Texto a buscar (Enter = ver todas): ");
        var entries = text is null ? session.Data.Ordered() : session.Data.Search(text);
        Console.WriteLine();
        if (entries.Count == 0)
        {
            Console.WriteLine($"No encontré nada con '{text}'.");
            return;
        }
        Actions.ListEntries(entries);
    }

    /// <summary>
    /// Elige una credencial: muestra las 10 más usadas y acepta número, nombre o texto a buscar.
    /// Si la búsqueda da una sola, la toma; si da varias, muestra solo esas.
    /// </summary>
    private static Entry? PickEntry(VaultSession session, string action)
    {
        if (session.Data.Entries.Count == 0)
        {
            Console.WriteLine("Tu bóveda está vacía. Usa la opción 5 para guardar una.");
            return null;
        }

        var shown = session.Data.Ordered();
        while (true)
        {
            Actions.ListEntries(shown, ListLimit);
            var answer = ConsoleIO.ReadOptional($"\n¿Cuál quieres {action}? Número, nombre o texto a buscar (Enter = volver): ");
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

    // ---------- utilidades de pantalla ----------

    /// <summary>Espera una tecla. Null si pasaron 5 minutos sin uso.</summary>
    private static char? ReadMenuKey()
    {
        if (Console.IsInputRedirected)
        {
            var line = Console.ReadLine();
            return string.IsNullOrEmpty(line) ? '0' : line.Trim().TrimStart('\uFEFF')[0];
        }

        var deadline = DateTime.UtcNow + IdleLock;
        while (DateTime.UtcNow < deadline)
        {
            if (Console.KeyAvailable)
            {
                return Console.ReadKey(intercept: true).KeyChar;
            }
            Thread.Sleep(100);
        }
        return null;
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
            Console.Clear();
        }
    }

    public static void Pause()
    {
        Console.Write("\nPresiona Enter para continuar...");
        Console.ReadLine();
    }
}
