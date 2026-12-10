using System.Runtime.Versioning;
using System.Security.Cryptography;
using UrbiKey.Crypto;
using UrbiKey.Vault;

namespace UrbiKey.Cli;

[SupportedOSPlatform("windows")]
public sealed class Commands(CliArgs args)
{
    private const int MinMasterLength = 12;
    private const int ClipboardSeconds = 20;
    private const int MaxTotpTries = 3;

    private readonly AppConfig _config = LoadConfig(args);

    public int Run() => args.Command switch
    {
        "init" => Init(),
        "add" => Add(),
        "get" => Get(),
        "list" or "ls" => List(),
        "remove" or "rm" => Remove(),
        "passwd" => ChangePassword(),
        "totp" => TotpCommand(),
        "gen" => Generate(),
        "where" => Where(),
        "version" or "--version" => Version(),
        "help" or "--help" or "-h" => Help(),
        _ => throw new UrbiException($"Comando desconocido: {args.Command}. Usa: urbikey help"),
    };

    private static AppConfig LoadConfig(CliArgs args)
    {
        var config = AppConfig.Load();
        if (args.Get("--vault") is { } vault)
        {
            config.VaultPath = vault;
        }
        if (args.Get("--keyfile") is { } keyfile)
        {
            config.KeyfilePath = keyfile;
        }
        return config;
    }

    // ---------- init ----------

    private int Init()
    {
        var vaultPath = _config.VaultPath;
        if (File.Exists(vaultPath))
        {
            throw new UrbiException($"Ya existe una bóveda en {vaultPath}.");
        }

        Console.WriteLine("Crear bóveda UrbiKey");
        Console.WriteLine($"Archivo: {vaultPath}");
        Console.WriteLine();

        var keyfilePath = args.Has("--no-keyfile") ? null : ChooseKeyfile();
        byte[]? keyfile = keyfilePath is null ? null : PrepareKeyfile(keyfilePath);

        var password = ConsoleIO.ReadNewSecret($"Nueva clave maestra (mín. {MinMasterLength}): ", MinMasterLength);
        try
        {
            Console.WriteLine("Creando... (unos segundos)");
            using var session = VaultSession.Create(vaultPath, password, keyfile, KdfParams.Default);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
            if (keyfile is not null)
            {
                CryptographicOperations.ZeroMemory(keyfile);
            }
        }

        _config.KeyfilePath = keyfilePath;
        _config.Save();

        Console.WriteLine();
        Console.WriteLine("Listo.");
        Console.WriteLine($"  Bóveda:        {vaultPath}");
        Console.WriteLine($"  Archivo llave: {keyfilePath ?? "(no usa)"}");
        Console.WriteLine();
        Console.WriteLine("Importante:");
        Console.WriteLine("  - Guarda copia de la bóveda y del archivo llave en otro lugar.");
        Console.WriteLine("  - Sin la clave maestra o sin el archivo llave no se recupera nada.");
        Console.WriteLine("  - Opcional: activa el código del celular con 'urbikey totp on'.");
        return 0;
    }

    private string ChooseKeyfile()
    {
        if (args.Get("--keyfile") is { } given)
        {
            return Path.GetFullPath(given);
        }
        Console.WriteLine("El archivo llave es la segunda llave. Lo ideal es un USB (ej. E:\\urbi.keyfile).");
        var answer = ConsoleIO.ReadOptional($"Ruta del archivo llave [Enter = {AppConfig.DefaultKeyfilePath}]: ");
        return Path.GetFullPath(answer ?? AppConfig.DefaultKeyfilePath);
    }

    private static byte[] PrepareKeyfile(string path)
    {
        if (File.Exists(path))
        {
            if (!ConsoleIO.Confirm($"Ya existe {path}. ¿Usarlo como archivo llave?"))
            {
                throw new UrbiException("Cancelado.");
            }
            return KeyDerivation.LoadKeyfile(path);
        }

        var keyfile = KeyDerivation.NewKeyfile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, keyfile);
        Console.WriteLine($"Archivo llave creado: {path}");
        return keyfile;
    }

    // ---------- add / get / list / remove ----------

    private int Add()
    {
        var name = args.RequireName();
        using var session = Unlock();

        var existing = session.Data.Find(name);
        if (existing is not null && !ConsoleIO.Confirm($"'{existing.Name}' ya existe. ¿Reemplazar?"))
        {
            Console.WriteLine("Sin cambios.");
            return 0;
        }

        var user = ConsoleIO.ReadOptional("Usuario (opcional): ");
        var secret = ReadEntrySecret();
        var url = ConsoleIO.ReadOptional("URL (opcional): ");
        var notes = ConsoleIO.ReadOptional("Notas (opcional): ");

        var now = DateTimeOffset.Now;
        if (existing is null)
        {
            session.Data.Entries.Add(new Entry
            {
                Name = name, User = user, Secret = secret, Url = url, Notes = notes, Created = now, Updated = now,
            });
        }
        else
        {
            existing.User = user;
            existing.Secret = secret;
            existing.Url = url;
            existing.Notes = notes;
            existing.Updated = now;
        }
        session.Data.Entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        session.Save();

        Console.WriteLine($"Guardado: {name}");
        return 0;
    }

    private string ReadEntrySecret()
    {
        if (args.Has("--gen"))
        {
            var length = args.Get("--gen") is { } raw && int.TryParse(raw, out var n) ? n : 24;
            Console.WriteLine($"Clave generada al azar ({length} caracteres).");
            return PasswordGenerator.Generate(length);
        }

        var bytes = ConsoleIO.ReadNewSecret("Clave a guardar: ", 1);
        try
        {
            return System.Text.Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private int Get()
    {
        var name = args.RequireName();
        Entry entry;
        using (var session = Unlock())
        {
            entry = session.Data.Find(name) ?? throw new UrbiException($"No existe '{name}'. Usa: urbikey list");
        }

        Console.WriteLine($"Nombre:  {entry.Name}");
        if (entry.User is not null) Console.WriteLine($"Usuario: {entry.User}");
        if (entry.Url is not null) Console.WriteLine($"URL:     {entry.Url}");
        if (entry.Notes is not null) Console.WriteLine($"Notas:   {entry.Notes}");

        if (args.Has("--show"))
        {
            Console.WriteLine($"Clave:   {entry.Secret}");
            return 0;
        }

        var toCopy = args.Has("--user") ? entry.User ?? "" : entry.Secret;
        CopyWithTimeout(toCopy, args.Has("--user") ? "Usuario" : "Clave");
        return 0;
    }

    private static void CopyWithTimeout(string text, string label)
    {
        Clipboard.SetText(text);
        var cleared = false;
        void ClearOnce()
        {
            if (!cleared)
            {
                cleared = true;
                Clipboard.ClearIfEquals(text);
            }
        }

        Console.CancelKeyPress += (_, e) =>
        {
            ClearOnce();
            Console.WriteLine();
            Console.WriteLine("Portapapeles borrado.");
        };

        for (var left = ClipboardSeconds; left > 0; left--)
        {
            Console.Write($"\r{label} copiada. Se borra en {left,2} s (Ctrl+C para borrar ya)  ");
            Thread.Sleep(1000);
        }
        ClearOnce();
        Console.WriteLine($"\r{label} borrada del portapapeles.                              ");
    }

    private int List()
    {
        using var session = Unlock();
        var entries = session.Data.Entries;
        if (entries.Count == 0)
        {
            Console.WriteLine("La bóveda está vacía. Agrega una con: urbikey add <nombre>");
            return 0;
        }

        var nameWidth = Math.Max(6, entries.Max(e => e.Name.Length));
        var userWidth = Math.Max(7, entries.Max(e => e.User?.Length ?? 0));
        Console.WriteLine($"{"Nombre".PadRight(nameWidth)}  {"Usuario".PadRight(userWidth)}  URL");
        Console.WriteLine($"{new string('-', nameWidth)}  {new string('-', userWidth)}  ---");
        foreach (var e in entries)
        {
            Console.WriteLine($"{e.Name.PadRight(nameWidth)}  {(e.User ?? "").PadRight(userWidth)}  {e.Url}");
        }
        Console.WriteLine($"\n{entries.Count} credencial(es).");
        return 0;
    }

    private int Remove()
    {
        var name = args.RequireName();
        using var session = Unlock();
        var entry = session.Data.Find(name) ?? throw new UrbiException($"No existe '{name}'.");
        if (!ConsoleIO.Confirm($"¿Borrar '{entry.Name}'?"))
        {
            Console.WriteLine("Sin cambios.");
            return 0;
        }
        session.Data.Entries.Remove(entry);
        session.Save();
        Console.WriteLine($"Borrado: {entry.Name}");
        return 0;
    }

    // ---------- passwd ----------

    private int ChangePassword()
    {
        using var session = Unlock();
        var newPassword = ConsoleIO.ReadNewSecret($"Nueva clave maestra (mín. {MinMasterLength}): ", MinMasterLength);
        byte[]? keyfile = session.UsesKeyfile ? KeyDerivation.LoadKeyfile(_config.KeyfilePath) : null;
        try
        {
            Console.WriteLine("Guardando...");
            session.ChangePassword(newPassword, keyfile, KdfParams.Default);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(newPassword);
            if (keyfile is not null)
            {
                CryptographicOperations.ZeroMemory(keyfile);
            }
        }
        Console.WriteLine("Clave maestra cambiada. Actualiza tus copias de respaldo.");
        return 0;
    }

    // ---------- totp ----------

    private int TotpCommand()
    {
        var action = args.Positional.FirstOrDefault()?.ToLowerInvariant() ?? "status";
        return action switch
        {
            "on" => TotpOn(),
            "off" => TotpOff(),
            "status" => TotpStatus(),
            _ => throw new UrbiException("Usa: urbikey totp on | off | status"),
        };
    }

    private int TotpOn()
    {
        using var session = Unlock();
        if (session.Data.TotpSecret is not null)
        {
            Console.WriteLine("El código del celular ya está activo.");
            return 0;
        }

        var secret = Totp.NewSecret();
        try
        {
            var base32 = Base32.Encode(secret);
            Console.WriteLine();
            Console.WriteLine("En Google o Microsoft Authenticator:");
            Console.WriteLine("  1. Toca '+' y elige 'Ingresar clave de configuración'.");
            Console.WriteLine("  2. Cuenta: UrbiKey");
            Console.WriteLine($"  3. Clave:  {Group(base32)}");
            Console.WriteLine("  4. Tipo:   Basada en el tiempo");
            Console.WriteLine();
            Console.WriteLine($"Enlace otpauth (para un lector de QR propio): {Totp.BuildUri(base32, Environment.UserName)}");
            Console.WriteLine();

            for (var i = 0; i < MaxTotpTries; i++)
            {
                var code = ConsoleIO.ReadOptional("Escribe el código que muestra el celular: ") ?? "";
                if (Totp.Verify(secret, code, DateTimeOffset.UtcNow))
                {
                    session.Data.TotpSecret = base32;
                    session.Save();
                    if (!Console.IsOutputRedirected)
                    {
                        Console.Clear(); // quita la clave TOTP de la pantalla
                    }
                    Console.WriteLine("Código del celular activado. Se pedirá cada vez que abras la bóveda.");
                    return 0;
                }
                Console.WriteLine("Código incorrecto.");
            }
            throw new UrbiException("No se activó. Revisa la hora del celular y del PC.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private int TotpOff()
    {
        using var session = Unlock();
        if (session.Data.TotpSecret is null)
        {
            Console.WriteLine("El código del celular no está activo.");
            return 0;
        }
        session.Data.TotpSecret = null;
        session.Save();
        Console.WriteLine("Código del celular desactivado. Ya puedes borrar la cuenta UrbiKey del autenticador.");
        return 0;
    }

    private int TotpStatus()
    {
        using var session = Unlock();
        Console.WriteLine(session.Data.TotpSecret is null ? "Código del celular: apagado" : "Código del celular: activo");
        return 0;
    }

    private static string Group(string text) =>
        string.Join(' ', Enumerable.Range(0, (text.Length + 3) / 4).Select(i => text.Substring(i * 4, Math.Min(4, text.Length - i * 4))));

    // ---------- otros ----------

    private int Generate()
    {
        var length = args.Positional.Count > 0 && int.TryParse(args.Positional[0], out var n) ? n : 24;
        var password = PasswordGenerator.Generate(length);
        CopyWithTimeout(password, "Clave");
        return 0;
    }

    private int Where()
    {
        Console.WriteLine($"Configuración: {AppConfig.ConfigPath}");
        Console.WriteLine($"Bóveda:        {_config.VaultPath} {(File.Exists(_config.VaultPath) ? "" : "(no existe)")}");
        Console.WriteLine($"Archivo llave: {_config.KeyfilePath ?? "(no usa)"}");
        return 0;
    }

    private static int Version()
    {
        Console.WriteLine($"UrbiKey {typeof(Commands).Assembly.GetName().Version?.ToString(3)}");
        return 0;
    }

    private static int Help()
    {
        Console.WriteLine("""
            UrbiKey - bóveda local de credenciales

            Uso: urbikey <comando> [opciones]

              init [--keyfile <ruta>] [--no-keyfile]   Crea la bóveda
              add <nombre> [--gen [largo]]            Guarda una credencial (--gen la crea al azar)
              get <nombre> [--user] [--show]          Copia la clave 20 s (--user copia el usuario)
              list                                    Lista nombres y usuarios
              remove <nombre>                         Borra una credencial
              passwd                                  Cambia la clave maestra
              totp on | off | status                  Código del celular (opcional)
              gen [largo]                             Genera una clave y la copia 20 s
              where                                   Muestra dónde están los archivos
              version                                 Versión

            Opciones para cualquier comando:
              --vault <ruta>      Usa otra bóveda
              --keyfile <ruta>    Usa otro archivo llave

            Cifrado: AES-256-GCM. Llave: Argon2id (64 MiB, 3 pasadas) con clave maestra + archivo llave.
            """);
        return 0;
    }

    // ---------- abrir ----------

    private VaultSession Unlock()
    {
        var path = _config.VaultPath;
        if (!File.Exists(path))
        {
            throw new UrbiException($"No existe la bóveda en {path}. Créala con: urbikey init");
        }

        var password = ConsoleIO.ReadSecret("Clave maestra: ");
        VaultSession session;
        try
        {
            session = VaultSession.Open(path, password, () => KeyDerivation.LoadKeyfile(_config.KeyfilePath));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }

        try
        {
            CheckTotp(session.Data);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    private static void CheckTotp(VaultData data)
    {
        if (data.TotpSecret is null)
        {
            return;
        }

        var secret = Base32.Decode(data.TotpSecret);
        try
        {
            for (var i = 0; i < MaxTotpTries; i++)
            {
                var code = ConsoleIO.ReadOptional("Código del celular: ") ?? "";
                if (Totp.Verify(secret, code, DateTimeOffset.UtcNow))
                {
                    return;
                }
                Console.WriteLine("Código incorrecto.");
            }
            throw new UrbiException("Demasiados intentos con el código del celular.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }
}
