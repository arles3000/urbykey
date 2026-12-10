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

    /// <summary>Carpeta de UrbiKey. URBIKEY_HOME la cambia (útil para pruebas o un USB).</summary>
    public static string HomeDir =>
        Environment.GetEnvironmentVariable("URBIKEY_HOME") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".urbikey");

    public static string ConfigPath => Path.Combine(HomeDir, "config.json");
    public static string DefaultVaultPath => Path.Combine(HomeDir, "urbi.keys");
    public static string DefaultKeyfilePath => Path.Combine(HomeDir, "urbi.keyfile");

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
