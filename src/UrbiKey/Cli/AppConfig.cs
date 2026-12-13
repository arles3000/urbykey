using System.Text.Json;
using System.Text.Json.Serialization;
using UrbiKey.Vault;

namespace UrbiKey.Cli;

/// <summary>
/// Dónde están los archivos. Solo rutas, nada secreto.
/// Vive en %USERPROFILE%\.urbikey\config.json. Las variables URBIKEY_VAULT y URBIKEY_KEYFILE y las opciones
/// --vault y --keyfile mandan sobre él solo en esa ejecución (<see cref="UseForThisRun"/>): Save() no las graba,
/// salvo al crear una bóveda (<see cref="KeepCurrentPaths"/>). Save() se llama también al cambiar el color,
/// al fallar la clave y al mover archivos.
/// </summary>
public sealed class AppConfig
{
    public string VaultPath { get; set; } = DefaultVaultPath;
    public string? KeyfilePath { get; set; }

    // Rutas solo para esta ejecución y lo que había en el archivo antes de aplicarlas.
    private string? _vaultForThisRun;
    private string? _keyfileForThisRun;
    private string _savedVaultPath = DefaultVaultPath;
    private string? _savedKeyfilePath;

    /// <summary>Tema del menú guiado: crema, azul, gris, verde, blanco u oscuro. La tecla T lo cambia.</summary>
    public string ThemeName { get; set; } = "crema";

    /// <summary>Intentos fallidos seguidos al abrir. Ver UnlockGuard.</summary>
    public int FailedAttempts { get; set; }
    public DateTimeOffset? LastFailedAt { get; set; }

    /// <summary>Carpeta de UrbiKey. URBIKEY_HOME la cambia (útil para pruebas o un USB).</summary>
    public static string HomeDir =>
        Environment.GetEnvironmentVariable("URBIKEY_HOME") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".urbikey");

    public const string VaultFileName = "urbi.keys";
    public const string KeyfileFileName = "urbi.keyfile";
    public const string DataFolderName = "UrbiKey";

    public static string ConfigPath => Path.Combine(HomeDir, "config.json");
    public static string DefaultVaultPath => Path.Combine(HomeDir, VaultFileName);
    public static string DefaultKeyfilePath => Path.Combine(HomeDir, KeyfileFileName);

    /// <summary>
    /// Carpeta sugerida para la primera vez: Documentos\UrbiKey (visible y fácil de respaldar).
    /// Si Documentos se sube a la nube (OneDrive suele hacerlo), C:\Users\&lt;tú&gt;\UrbiKey, que queda solo en este equipo.
    /// </summary>
    public static string DefaultDataDir
    {
        get
        {
            if (Environment.GetEnvironmentVariable("URBIKEY_HOME") is { Length: > 0 })
            {
                return Path.Combine(HomeDir, DataFolderName);
            }
            return DocumentsCloud is null
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DataFolderName)
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), DataFolderName);
        }
    }

    /// <summary>Servicio de nube que sincroniza la carpeta Documentos (p. ej. "OneDrive"), o null si es local.</summary>
    public static string? DocumentsCloud =>
        CloudFolders.ServiceFor(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

    /// <summary>Siempre trabaja dentro de una carpeta UrbiKey: "D:\" -> "D:\UrbiKey". Si ya se llama así, la deja.</summary>
    public static string UrbiKeyFolder(string baseDir)
    {
        var full = Path.GetFullPath(baseDir.Trim().Trim('"'));
        var name = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar));
        return string.Equals(name, DataFolderName, StringComparison.OrdinalIgnoreCase)
            ? full
            : Path.Combine(full, DataFolderName);
    }

    public static AppConfig Load()
    {
        var config = ReadFile() ?? new AppConfig();
        config._savedVaultPath = config.VaultPath;
        config._savedKeyfilePath = config.KeyfilePath;
        config.UseForThisRun(
            Environment.GetEnvironmentVariable("URBIKEY_VAULT"),
            Environment.GetEnvironmentVariable("URBIKEY_KEYFILE"));
        return config;
    }

    /// <summary>Lee config.json. Si está dañado usa la copia config.json.bak; si tampoco sirve, explica qué hacer.</summary>
    private static AppConfig? ReadFile()
    {
        if (!File.Exists(ConfigPath))
        {
            return null;
        }
        if (TryParse(ConfigPath, out var config))
        {
            return config;
        }
        var backup = AtomicFile.BackupPath(ConfigPath);
        if (File.Exists(backup) && TryParse(backup, out config))
        {
            Console.Error.WriteLine($"Aviso: {ConfigPath} estaba dañado. Usé la copia anterior ({Path.GetFileName(backup)}).");
            return config;
        }
        throw new UrbiException(
            $"No pude leer la configuración: {ConfigPath} está dañado. " +
            "Ahí solo están las rutas de tus archivos y el color; tus claves no se tocaron. " +
            "Ábrelo con el Bloc de notas y revisa las rutas de \"vaultPath\" y \"keyfilePath\".");
    }

    private static bool TryParse(string path, out AppConfig? config)
    {
        try
        {
            config = JsonSerializer.Deserialize(File.ReadAllText(path), ConfigJsonContext.Default.AppConfig);
            return true;
        }
        catch (JsonException)
        {
            config = null;
            return false;
        }
    }

    /// <summary>Usa estas rutas solo en esta ejecución (variables o --vault / --keyfile). No se graban.</summary>
    public void UseForThisRun(string? vaultPath, string? keyfilePath)
    {
        if (!string.IsNullOrWhiteSpace(vaultPath))
        {
            VaultPath = vaultPath;
            _vaultForThisRun = vaultPath;
        }
        if (!string.IsNullOrWhiteSpace(keyfilePath))
        {
            KeyfilePath = keyfilePath;
            _keyfileForThisRun = keyfilePath;
        }
    }

    /// <summary>El archivo llave actual pasa a ser el guardado, aunque haya venido solo para esta ejecución.</summary>
    public void KeepKeyfilePath() => _keyfileForThisRun = null;

    /// <summary>Las rutas actuales pasan a ser las guardadas (al crear una bóveda).</summary>
    public void KeepCurrentPaths()
    {
        _vaultForThisRun = null;
        _keyfileForThisRun = null;
    }

    /// <summary>
    /// Guarda sin dejar el archivo a medias (.tmp + reemplazo, la versión anterior queda en config.json.bak).
    /// Una ruta que vino solo para esta ejecución y no cambió se graba como estaba en el archivo.
    /// </summary>
    public void Save()
    {
        var (vault, keyfile) = (VaultPath, KeyfilePath);
        if (_vaultForThisRun is not null && string.Equals(VaultPath, _vaultForThisRun, StringComparison.Ordinal))
        {
            VaultPath = _savedVaultPath;
        }
        if (_keyfileForThisRun is not null && string.Equals(KeyfilePath, _keyfileForThisRun, StringComparison.Ordinal))
        {
            KeyfilePath = _savedKeyfilePath;
        }
        try
        {
            Directory.CreateDirectory(HomeDir);
            AtomicFile.Write(ConfigPath, JsonSerializer.SerializeToUtf8Bytes(this, ConfigJsonContext.Default.AppConfig));
            _savedVaultPath = VaultPath;
            _savedKeyfilePath = KeyfilePath;
        }
        finally
        {
            (VaultPath, KeyfilePath) = (vault, keyfile);
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(AppConfig))]
internal sealed partial class ConfigJsonContext : JsonSerializerContext;
