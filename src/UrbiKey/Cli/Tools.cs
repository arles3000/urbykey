using System.Runtime.Versioning;
using System.Security.Cryptography;
using UrbiKey.Crypto;
using UrbiKey.Vault;

namespace UrbiKey.Cli;

/// <summary>Herramientas del menú: revisar, importar, respaldar y mover.</summary>
[SupportedOSPlatform("windows")]
public static class Tools
{
    private const long MaxCsvBytes = 20 * 1024 * 1024;

    // ---------- revisar mis claves ----------

    public static void Review(VaultSession session)
    {
        var items = PasswordReview.Run(session.Data, DateTimeOffset.Now);
        if (items.Count == 0)
        {
            Console.WriteLine("¡Todo bien! Ninguna clave es débil, repetida ni vieja.");
            return;
        }

        var label = new Dictionary<Problem, string>
        {
            [Problem.Weak] = "Débil",
            [Problem.Repeated] = "Repetida",
            [Problem.Old] = "Vieja",
        };
        Console.WriteLine($"Encontré {items.Count} cosa(s) para mejorar:\n");
        var nameWidth = Math.Max(6, items.Max(i => i.Entry.Name.Length));
        Console.WriteLine($"#   {"Problema",-9} {"Nombre".PadRight(nameWidth)}  Detalle");
        Console.WriteLine($"--  {new string('-', 9)} {new string('-', nameWidth)}  -------");
        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            Console.WriteLine($"{i + 1,-3} {label[it.Problem],-9} {it.Entry.Name.PadRight(nameWidth)}  {it.Detail}");
        }
        Console.WriteLine($"\nViejas = más de {PasswordReview.OldDays} días sin cambiar.");

        var answer = ConsoleIO.ReadOptional("\n¿Cambiar una ahora? Escribe su número (Enter = volver): ");
        if (int.TryParse(answer, out var n) && n >= 1 && n <= items.Count)
        {
            Console.WriteLine();
            Actions.EditEntry(session, items[n - 1].Entry);
        }
    }

    // ---------- importar del navegador ----------

    public static void ImportFromBrowser(VaultSession session)
    {
        Console.WriteLine("""
            Importar claves del navegador

            Primero exporta tus claves a un archivo .csv:
              Chrome:  chrome://password-manager/settings  -> Exportar contraseñas
              Edge:    edge://wallet/passwords  -> ... -> Exportar contraseñas
              Firefox: about:logins  -> ... -> Exportar inicios de sesión

            """);
        var raw = ConsoleIO.ReadOptional("Arrastra aquí el archivo .csv y presiona Enter (Enter solo = volver): ");
        if (raw is null)
        {
            return;
        }
        var path = raw.Trim().Trim('"');
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new UrbiException($"No encuentro el archivo: {path}");
        }
        if (info.Length > MaxCsvBytes)
        {
            throw new UrbiException("El archivo es demasiado grande para ser un CSV de claves.");
        }

        var found = BrowserCsv.Parse(File.ReadAllText(path));
        var fresh = found.Where(f => !IsDuplicate(session.Data, f)).ToList();
        Console.WriteLine($"\nEn el archivo hay {found.Count} clave(s).");
        Console.WriteLine($"  Nuevas:            {fresh.Count}");
        Console.WriteLine($"  Ya las tienes:     {found.Count - fresh.Count} (no se repiten)");

        if (fresh.Count > 0 && ConsoleIO.Confirm($"\n¿Importar {fresh.Count} clave(s) al grupo 'Navegador'?"))
        {
            foreach (var e in fresh)
            {
                e.Name = session.Data.UniqueName(e.Name);
                session.Data.Entries.Add(e);
            }
            session.Data.Entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            session.Save();
            Console.WriteLine($"Importadas: {fresh.Count}.");
        }

        Console.WriteLine($"\n¡Ojo! {info.Name} tiene tus claves SIN cifrar. Cualquiera puede leerlo.");
        if (ConsoleIO.Confirm("¿Lo borro ahora? (no va a la papelera)"))
        {
            File.Delete(path);
            Console.WriteLine("Archivo borrado.");
        }
        else
        {
            Console.WriteLine("No lo borré. Bórralo tú cuanto antes.");
        }
    }

    private static bool IsDuplicate(VaultData data, Entry e) =>
        data.Entries.Any(x =>
            string.Equals(x.Secret, e.Secret, StringComparison.Ordinal)
            && string.Equals(x.User, e.User, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Url, e.Url, StringComparison.OrdinalIgnoreCase));

    // ---------- respaldo ----------

    public static void Backup(VaultSession session, AppConfig config)
    {
        Console.WriteLine("Respaldo: copia tu bóveda (sigue cifrada) a otro lugar.\n");
        var withKeyfile = session.UsesKeyfile && config.KeyfilePath is not null;
        var mode = 1;
        if (withKeyfile)
        {
            mode = Interactive.Choose("¿Qué copio?", new List<(string, Func<int>)>
            {
                ("Bóveda y archivo llave, cada uno a un lugar distinto  <- recomendado", () => 1),
                ("Solo la bóveda", () => 2),
                ("Bóveda y archivo llave en el mismo lugar  <- menos seguro", () => 3),
            });
            Console.WriteLine();
        }

        // Primero se preguntan los dos destinos y después se copia: si eliges "0. Volver" no queda un respaldo a medias.
        var stamp = $"Respaldo_{DateTime.Now:yyyy-MM-dd_HHmm}";
        var vaultDir = Path.Combine(ChooseDestination("¿Dónde guardo la copia de la bóveda?"), stamp);
        string? keyDir = null;
        if (withKeyfile && mode != 2)
        {
            keyDir = mode == 3
                ? vaultDir
                : Path.Combine(ChooseDestination("\n¿Dónde guardo la copia del archivo llave? (otro lugar)"), stamp);
            if (mode == 1 && string.Equals(keyDir, vaultDir, StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Elegiste el mismo lugar. Igual los copio, pero es menos seguro.");
            }
        }

        var copies = new List<string> { CopyVerified(session.Path, vaultDir, AppConfig.VaultFileName) };
        if (keyDir is not null)
        {
            copies.Add(CopyVerified(config.KeyfilePath!, keyDir, AppConfig.KeyfileFileName));
        }

        Console.WriteLine("\nRespaldo listo y comprobado:");
        foreach (var c in copies)
        {
            Console.WriteLine($"  {c}");
        }
        if (mode == 3)
        {
            Console.WriteLine("Ojo: con los dos archivos juntos, solo falta tu clave maestra para abrir.");
        }
    }

    /// <summary>Copia el archivo y comprueba que la copia es idéntica (SHA-256).</summary>
    private static string CopyVerified(string source, string destDir, string fileName)
    {
        Directory.CreateDirectory(destDir);
        var dest = Path.Combine(destDir, fileName);
        if (File.Exists(dest))
        {
            throw new UrbiException($"Ya existe {dest}. No lo sobrescribo.");
        }
        File.Copy(source, dest);
        if (!SameContent(source, dest))
        {
            File.Delete(dest);
            throw new UrbiException($"La copia de {fileName} salió distinta. No se guardó. Revisa el disco o USB.");
        }
        return dest;
    }

    private static bool SameContent(string a, string b)
    {
        using var fa = File.OpenRead(a);
        using var fb = File.OpenRead(b);
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(fa), SHA256.HashData(fb));
    }

    // ---------- mover mis archivos ----------

    public static void MoveFiles(VaultSession session, AppConfig config)
    {
        Console.WriteLine("Mover mis archivos\n");
        Console.WriteLine($"  Bóveda:        {session.Path}");
        Console.WriteLine($"  Archivo llave: {(session.UsesKeyfile ? config.KeyfilePath : "(no usa)")}\n");

        var what = Interactive.Choose("¿Qué muevo?", new List<(string, Func<int>)>
        {
            ("La bóveda", () => 1),
            ("El archivo llave", () => 2),
        }); // "0. Volver" lo agrega Choose
        Console.WriteLine();
        switch (what)
        {
            case 1:
                MoveVault(session, config);
                break;
            case 2:
                MoveKeyfile(session, config);
                break;
        }
    }

    private static void MoveVault(VaultSession session, AppConfig config)
    {
        var folder = ChooseDestination("¿A dónde muevo la bóveda?");
        var newPath = Path.Combine(folder, AppConfig.VaultFileName);
        if (!ConsoleIO.Confirm($"¿Mover la bóveda a {newPath}?"))
        {
            Console.WriteLine("Sin cambios.");
            return;
        }
        Directory.CreateDirectory(folder);
        session.MoveTo(newPath);
        config.VaultPath = session.Path;
        config.Save();
        Console.WriteLine($"Bóveda movida a {session.Path}. La copia vieja se borró.");
        Console.WriteLine("Si tenías respaldos, siguen sirviendo.");
    }

    private static void MoveKeyfile(VaultSession session, AppConfig config)
    {
        if (!session.UsesKeyfile || config.KeyfilePath is null)
        {
            Console.WriteLine("Esta bóveda no usa archivo llave.");
            return;
        }
        var oldPath = config.KeyfilePath;
        if (!File.Exists(oldPath))
        {
            throw new UrbiException($"No encuentro el archivo llave en {oldPath}. ¿Conectaste el USB?");
        }

        var folder = ChooseDestination("¿A dónde muevo el archivo llave? (ideal un USB)");
        var newPath = Path.Combine(folder, AppConfig.KeyfileFileName);
        if (string.Equals(Path.GetFullPath(newPath), Path.GetFullPath(oldPath), StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("El archivo llave ya está ahí.");
            return;
        }
        if (!ConsoleIO.Confirm($"¿Mover el archivo llave a {newPath}?"))
        {
            Console.WriteLine("Sin cambios.");
            return;
        }

        CopyVerified(oldPath, folder, AppConfig.KeyfileFileName);
        config.KeyfilePath = newPath;
        config.Save();
        File.Delete(oldPath);
        Console.WriteLine($"Archivo llave movido a {newPath}.");
        if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(newPath)), Path.GetDirectoryName(session.Path), StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Ojo: quedó junto a la bóveda. Es menos seguro.");
        }
    }

    // ---------- archivo llave nuevo ----------

    /// <summary>
    /// Archivo llave nuevo, para cuando se pierde el USB o alguien pudo copiar la llave. Pide la clave maestra
    /// (la llave AES sale de clave + archivo llave), vuelve a cifrar la bóveda y comprueba que abre con el archivo nuevo.
    /// </summary>
    public static void NewKeyfile(VaultSession session, AppConfig config)
    {
        if (!session.UsesKeyfile || config.KeyfilePath is not { } currentPath)
        {
            Console.WriteLine("Esta bóveda no usa archivo llave.");
            return;
        }
        Console.WriteLine($"""
            Archivo llave nuevo

            Úsalo si perdiste el USB o crees que alguien copió tu archivo llave.
            UrbiKey crea una llave nueva y vuelve a cifrar tu bóveda con ella:
            la llave vieja deja de abrir tu bóveda.

            Abriste con: {currentPath}

            """);
        if (!File.Exists(currentPath))
        {
            throw new UrbiException($"No encuentro el archivo llave con el que abriste ({currentPath}). Conéctalo y vuelve a intentar.");
        }

        var folder = ChooseDestination("¿Dónde guardo el archivo llave nuevo? (ideal un USB)");
        var newPath = Path.Combine(folder, AppConfig.KeyfileFileName);
        var replacesCurrent = string.Equals(Path.GetFullPath(newPath), Path.GetFullPath(currentPath), StringComparison.OrdinalIgnoreCase);
        if (!replacesCurrent && File.Exists(newPath))
        {
            throw new UrbiException($"Ya hay un archivo llave en {newPath}. Puede ser de otra bóveda: no lo toco. Elige otra carpeta.");
        }

        var password = ConsoleIO.ReadSecret("Escribe tu clave maestra para confirmar (Enter = volver): ");
        try
        {
            if (password.Length == 0)
            {
                throw new CancelledException();
            }
            ReplaceKeyfile(session, password, currentPath, newPath, replacesCurrent);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }

        config.KeyfilePath = newPath;
        config.KeepKeyfilePath(); // aunque hayas abierto con un respaldo de la llave, desde ahora se usa la nueva
        config.Save();

        Console.WriteLine($"""

            Archivo llave nuevo listo: {newPath}
            La llave vieja ya no abre tu bóveda.

            ¡IMPORTANTE!
              - Guarda una copia del archivo llave NUEVO en otro lugar. Si lo pierdes
                y no tienes copia, nadie puede abrir tu bóveda.
              - Tus respaldos viejos NO cambiaron: siguen abriendo con la llave VIEJA
                y tu clave maestra. Si la llave vieja pudo caer en otras manos, borra
                las carpetas de respaldo viejas (Respaldo_<fecha>).
            """);
        if (!replacesCurrent && File.Exists(currentPath))
        {
            Console.WriteLine($"  - El archivo llave viejo sigue en {currentPath}. Ya no abre tu bóveda: bórralo si no lo necesitas.");
        }
        Console.WriteLine();
        OfferBackup(session, config);
    }

    /// <summary>Crea la llave nueva, vuelve a cifrar y comprueba. Si falla antes de que la bóveda use la nueva, no cambia nada.</summary>
    private static void ReplaceKeyfile(VaultSession session, byte[] password, string currentPath, string newPath, bool replacesCurrent)
    {
        var current = KeyDerivation.LoadKeyfile(currentPath);
        var fresh = KeyDerivation.NewKeyfile();
        // En la misma ruta, la nueva se escribe aparte: la vieja se reemplaza solo cuando la bóveda ya usa la nueva.
        var pending = replacesCurrent ? newPath + ".nuevo" : newPath;
        try
        {
            if (!session.Matches(password, current))
            {
                throw new WrongCredentialsException("Esa no es tu clave maestra. No cambié nada.");
            }
            WriteVerified(pending, fresh);

            Console.WriteLine("Guardando...");
            try
            {
                session.ChangePassword(password, fresh, KdfParams.Default); // misma clave, llave nueva; borra el .bak viejo
            }
            catch
            {
                File.Delete(pending); // la bóveda sigue con la llave vieja
                throw;
            }

            if (replacesCurrent)
            {
                PutInPlace(pending, newPath);
            }
            using (VaultSession.Open(session.Path, password, () => KeyDerivation.LoadKeyfile(newPath)))
            {
                // Abre con el archivo que quedó en disco.
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(current);
            CryptographicOperations.ZeroMemory(fresh);
        }
    }

    private static void WriteVerified(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, content);
        var written = File.ReadAllBytes(path);
        var same = written.AsSpan().SequenceEqual(content);
        CryptographicOperations.ZeroMemory(written);
        if (!same)
        {
            File.Delete(path);
            throw new UrbiException("No pude escribir bien el archivo llave nuevo. No cambié nada.");
        }
    }

    private static void PutInPlace(string pending, string finalPath)
    {
        try
        {
            File.Move(pending, finalPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new UrbiException(
                $"Tu bóveda ya usa el archivo llave nuevo, pero no pude ponerlo en {finalPath}. " +
                $"Está en {pending}: cámbiale el nombre a {AppConfig.KeyfileFileName}. No lo borres.");
        }
    }

    /// <summary>Después de cambiar la clave maestra o el archivo llave: ofrece el respaldo en ese momento.</summary>
    internal static void OfferBackup(VaultSession session, AppConfig config)
    {
        if (ConsoleIO.Confirm("¿Hago el respaldo nuevo ahora?"))
        {
            try
            {
                Backup(session, config);
                return;
            }
            catch (CancelledException)
            {
                // Lo ya cambiado queda; solo se canceló el respaldo.
            }
        }
        Console.WriteLine("No hice el respaldo. Hazlo pronto con la opción 9 del menú.");
    }

    /// <summary>USB conectado u otra carpeta. Siempre termina en ...\UrbiKey.</summary>
    private static string ChooseDestination(string question)
    {
        var options = new List<(string, Func<string>)>();
        foreach (var usb in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable && d.IsReady))
        {
            var dir = AppConfig.UrbiKeyFolder(usb.RootDirectory.FullName);
            var name = string.IsNullOrWhiteSpace(usb.VolumeLabel) ? usb.Name : $"{usb.Name} ({usb.VolumeLabel})";
            options.Add(($"USB {name}: {dir}", () => dir));
        }
        options.Add(("Otra carpeta que yo escribo", () => Interactive.AskFolder("E:\\")));
        return Interactive.Choose(question, options);
    }
}
