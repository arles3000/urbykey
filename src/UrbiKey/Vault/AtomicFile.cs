namespace UrbiKey.Vault;

/// <summary>Guarda sin riesgo de dejar el archivo a medias si se corta la luz.</summary>
public static class AtomicFile
{
    public static string BackupPath(string path) => path + ".bak";

    public static void Write(string path, byte[] content)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";

        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            fs.Write(content);
            fs.Flush(flushToDisk: true);
        }

        if (File.Exists(path))
        {
            // La versión anterior queda en .bak (también cifrada).
            File.Replace(tmp, path, BackupPath(path));
        }
        else
        {
            File.Move(tmp, path);
        }
    }

    public static void DeleteBackup(string path)
    {
        var bak = BackupPath(path);
        if (File.Exists(bak))
        {
            File.Delete(bak);
        }
    }
}
