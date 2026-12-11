using System.Text.Json;
using System.Text.Json.Serialization;

namespace UrbiKey.Cli;

/// <summary>
/// Dónde están los archivos. Solo rutas, nada secreto.
/// Vive en %USERPROFILE%\.urbikey\config.json. Variables URBIKEY_VAULT y URBIKEY_KEYFILE mandan sobre él.
/// Ojo: Load() deja esas variables dentro del objeto; Save() solo se llama en init.
/// </summary>
public sealed class AppConfig
{
    public string VaultPath { get; set; } = DefaultVaultPath;
    public string? KeyfilePath { get; set; }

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

    /// <summary>Carpeta sugerida para la primera vez: Documentos\UrbiKey (visible y fácil de respaldar).</summary>
    public static string DefaultDataDir =>
        Environment.GetEnvironmentVariable("URBIKEY_HOME") is { Length: > 0 }
            ? Path.Combine(HomeDir, DataFolderName)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DataFolderName);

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
        var config = File.Exists(ConfigPath)
            ? JsonSerializer.Deserialize(File.ReadAllText(ConfigPath), ConfigJsonContext.Default.AppConfig) ?? new AppConfig()
            : new AppConfig();

        var envVault = Environment.GetEnvironmentVariable("URBIKEY_VAULT");
        var envKeyfile = Environment.GetEnvironmentVariable("URBIKEY_KEYFILE");
        if (!string.IsNullOrWhiteSpace(envVault))
        {
            config.VaultPath = envVault;
        }
        if (!string.IsNullOrWhiteSpace(envKeyfile))
        {
            config.KeyfilePath = envKeyfile;
        }
        return config;
    }

    public void Save()
    {
        Directory.CreateDirectory(HomeDir);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, ConfigJsonContext.Default.AppConfig));
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(AppConfig))]
internal sealed partial class ConfigJsonContext : JsonSerializerContext;
