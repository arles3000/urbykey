using System.Runtime.Versioning;
using UrbiKey.Crypto;
using UrbiKey.Vault;

namespace UrbiKey.Cli;

/// <summary>Modo comandos: urbikey &lt;comando&gt; [opciones].</summary>
[SupportedOSPlatform("windows")]
public sealed class Commands(CliArgs args)
{
    private readonly AppConfig _config = LoadConfig(args);

    public int Run() => args.Command switch
    {
        "init" => Init(),
        "add" => Add(),
        "get" => Get(),
        "list" or "ls" or "search" or "buscar" => List(),
        "remove" or "rm" => Remove(),
        "passwd" => ChangePassword(),
        "totp" => TotpCommand(),
        "gen" => Generate(),
        "where" => Where(),
        "guia" or "guide" or "ayuda" => Guide(),
        "version" or "--version" => Version(),
        "help" or "--help" or "-h" => Help(),
        _ => throw new UrbiException($"Comando desconocido: {args.Command}. Usa: urbikey help"),
    };

    public static AppConfig LoadConfig(CliArgs args)
    {
        var config = AppConfig.Load();
        config.UseForThisRun(args.Get("--vault"), args.Get("--keyfile")); // no se graban en config.json
        return config;
    }

    private int Init()
    {
        string? keyfilePath = null;
        if (!args.Has("--no-keyfile"))
        {
            keyfilePath = args.Get("--keyfile") is { } given
                ? Path.GetFullPath(given)
                : Path.GetFullPath(ConsoleIO.ReadOptional($"Ruta del archivo llave [Enter = {AppConfig.DefaultKeyfilePath}]: ")
                                   ?? AppConfig.DefaultKeyfilePath);
        }
        using var session = Actions.CreateVault(_config, keyfilePath);
        Console.WriteLine("Opcional: activa el código del celular con 'urbikey totp on'.");
        return 0;
    }

    private int Add()
    {
        var name = args.RequireName();
        int? gen = null;
        if (args.Has("--gen"))
        {
            gen = args.Get("--gen") is { } raw && int.TryParse(raw, out var n) ? n : 24;
        }
        using var session = Actions.Unlock(_config);
        Actions.AddEntry(session, name, gen);
        return 0;
    }

    private int Get()
    {
        var name = args.RequireName();
        Entry entry;
        using (var session = Actions.Unlock(_config))
        {
            entry = session.Data.Find(name) ?? throw new UrbiException($"No existe '{name}'. Busca con: urbikey search {name}");
            Actions.RecordUse(session, entry);
        }

        Actions.PrintEntry(entry);
        if (args.Has("--show"))
        {
            Console.WriteLine($"Clave:   {entry.Secret}");
            return 0;
        }

        var copyUser = args.Has("--user");
        Actions.CopyWithTimeout(copyUser ? entry.User ?? "" : entry.Secret, copyUser ? "Usuario" : "Clave");
        return 0;
    }

    /// <summary>list [texto] y search texto: más usadas primero; con texto, filtra.</summary>
    private int List()
    {
        var text = args.Positional.Count > 0 ? string.Join(' ', args.Positional) : null;
        if (args.Command == "search" && text is null)
        {
            throw new UrbiException("Falta el texto. Ejemplo: urbikey search correo");
        }

        using var session = Actions.Unlock(_config);
        var entries = text is null ? session.Data.Ordered() : session.Data.Search(text);
        if (entries.Count == 0 && text is not null)
        {
            Console.WriteLine($"No encontré nada con '{text}'.");
            return 0;
        }
        Actions.ListEntries(entries);
        return 0;
    }

    private int Remove()
    {
        var name = args.RequireName();
        using var session = Actions.Unlock(_config);
        var entry = session.Data.Find(name) ?? throw new UrbiException($"No existe '{name}'.");
        Actions.RemoveEntry(session, entry);
        return 0;
    }

    private int ChangePassword()
    {
        using var session = Actions.Unlock(_config);
        Actions.ChangePassword(session, _config);
        return 0;
    }

    private int TotpCommand()
    {
        var action = args.Positional.FirstOrDefault()?.ToLowerInvariant() ?? "status";
        if (action is not ("on" or "off" or "status" or "rescue"))
        {
            throw new UrbiException("Usa: urbikey totp on | off | status | rescue");
        }

        using var session = Actions.Unlock(_config);
        switch (action)
        {
            case "on":
                Actions.TotpOn(session);
                break;
            case "off":
                Actions.TotpOff(session);
                break;
            case "rescue":
                if (session.Data.TotpSecret is null)
                {
                    throw new UrbiException("Primero activa el código del celular: urbikey totp on");
                }
                Actions.ShowRecoveryCodes(Actions.ReplaceRecoveryCodes(session));
                break;
            default:
                Console.WriteLine(session.Data.TotpSecret is null
                    ? "Código del celular: apagado"
                    : $"Código del celular: activo | códigos de rescate sin usar: {session.Data.RecoveryCodeHashes.Count}");
                break;
        }
        return 0;
    }

    private int Generate()
    {
        var length = args.Positional.Count > 0 && int.TryParse(args.Positional[0], out var n) ? n : 24;
        Actions.CopyWithTimeout(PasswordGenerator.Generate(length), "Clave");
        return 0;
    }

    private int Where()
    {
        Console.WriteLine($"Configuración: {AppConfig.ConfigPath}");
        Console.WriteLine($"Bóveda:        {_config.VaultPath} {(File.Exists(_config.VaultPath) ? "" : "(no existe)")}{CloudNote(_config.VaultPath)}");
        Console.WriteLine($"Archivo llave: {_config.KeyfilePath ?? "(no usa)"}{CloudNote(_config.KeyfilePath)}");
        return 0;
    }

    private static string CloudNote(string? path) =>
        CloudFolders.ServiceFor(path) is { } service ? $"  <- ¡se sube a {service}!" : "";

    private static int Guide()
    {
        Guia.Print();
        return 0;
    }

    private static int Version()
    {
        Console.WriteLine(AppInfo.Title);
        return 0;
    }

    private static int Help()
    {
        Console.WriteLine($"""
            {AppInfo.Title} - bóveda local de credenciales

            La forma fácil: haz doble clic en urbikey.exe y sigue el menú.

            Uso con comandos: urbikey <comando> [opciones]

              init [--keyfile <ruta>] [--no-keyfile]   Crea la bóveda
              add <nombre> [--gen [largo]]            Guarda una credencial (--gen la crea al azar)
              get <nombre> [--user] [--show]          Copia la clave 20 s (--user copia el usuario)
              list [texto]                            Lista (las más usadas primero)
              search <texto>                          Busca por nombre, usuario, web o notas
              remove <nombre>                         Borra una credencial
              passwd                                  Cambia la clave maestra
              totp on | off | status                  Código del celular (opcional)
              totp rescue                             Crea 8 códigos de rescate nuevos
              gen [largo]                             Genera una clave y la copia 20 s
              where                                   Muestra dónde están los archivos
              guia                                    Explica paso a paso cómo funciona
              version                                 Versión

            Opciones para cualquier comando:
              --vault <ruta>      Usa otra bóveda
              --keyfile <ruta>    Usa otro archivo llave
            """);
        return 0;
    }
}
