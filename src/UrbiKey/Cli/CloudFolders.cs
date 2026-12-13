namespace UrbiKey.Cli;

/// <summary>
/// Detecta carpetas que se sincronizan con la nube (OneDrive, Dropbox, Google Drive, iCloud).
/// UrbiKey no usa internet, pero lo que quede en esas carpetas lo sube el programa de la nube.
/// Windows 11 suele mover Documentos y Escritorio a OneDrive sin que la persona lo note.
/// </summary>
public static class CloudFolders
{
    // OneDrive pone la ruta de cada cuenta (personal y de trabajo) en estas variables.
    private static readonly string[] OneDriveVariables = ["OneDrive", "OneDriveConsumer", "OneDriveCommercial"];

    // Carpetas que crean otros programas de sincronización.
    private static readonly (string Folder, string Service)[] KnownFolders =
    [
        ("OneDrive", "OneDrive"),
        ("Dropbox", "Dropbox"),
        ("Google Drive", "Google Drive"),
        ("My Drive", "Google Drive"),
        ("Mi unidad", "Google Drive"),
        ("iCloudDrive", "iCloud"),
        ("iCloud Drive", "iCloud"),
    ];

    /// <summary>Nombre del servicio si la carpeta (o el archivo) se sube a la nube; null si queda solo en este equipo.</summary>
    public static string? ServiceFor(string? path) => ServiceFor(path, Environment.GetEnvironmentVariable);

    internal static string? ServiceFor(string? path, Func<string, string?> getVariable)
    {
        var full = TryFullPath(path);
        if (full is null)
        {
            return null;
        }

        foreach (var variable in OneDriveVariables)
        {
            if (TryFullPath(getVariable(variable)) is { } root && IsInside(full, root))
            {
                return "OneDrive";
            }
        }

        // Por si la variable no está: "OneDrive", "OneDrive - Empresa", "Dropbox"...
        foreach (var part in full.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase))
            {
                return "OneDrive";
            }
            foreach (var (folder, service) in KnownFolders)
            {
                if (string.Equals(part, folder, StringComparison.OrdinalIgnoreCase))
                {
                    return service;
                }
            }
        }
        return null;
    }

    /// <summary>Aviso si la bóveda o el archivo llave están en una carpeta que se sube a la nube; null si los dos son locales.</summary>
    public static string? Warning(string vaultPath, string? keyfilePath) =>
        Warning(vaultPath, keyfilePath, Environment.GetEnvironmentVariable);

    internal static string? Warning(string vaultPath, string? keyfilePath, Func<string, string?> getVariable) =>
        (ServiceFor(vaultPath, getVariable), ServiceFor(keyfilePath, getVariable)) switch
        {
            ({ } vault, { }) =>
                $"¡Ojo! Tu bóveda y tu archivo llave se suben a la nube ({vault}). Con los dos, a quien entre a esa cuenta " +
                "solo le falta tu clave maestra. Muévelos con la opción M.",
            ({ } vault, null) => $"¡Ojo! Tu bóveda está en una carpeta que se sube a {vault}. Muévela con la opción M.",
            (null, { } key) => $"¡Ojo! Tu archivo llave está en una carpeta que se sube a {key}. Muévelo con la opción M.",
            _ => null,
        };

    private static string? TryFullPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool IsInside(string full, string root)
    {
        var withSlash = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return (full.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar)
            .StartsWith(withSlash, StringComparison.OrdinalIgnoreCase);
    }
}
