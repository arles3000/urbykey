using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using UrbiKey.Crypto;
using UrbiKey.Vault;

namespace UrbiKey.Cli;

/// <summary>Acciones sobre la bóveda. Las usan los comandos y el menú guiado.</summary>
[SupportedOSPlatform("windows")]
public static class Actions
{
    public const int MinMasterLength = 12;
    public const int ClipboardSeconds = 20;
    public const int MaxTotpTries = 3;

    // ---------- crear ----------

    /// <summary>Crea la bóveda, guarda la configuración y la deja abierta.</summary>
    public static VaultSession CreateVault(AppConfig config, string? keyfilePath)
    {
        if (File.Exists(config.VaultPath))
        {
            throw new UrbiException($"Ya existe una bóveda en {config.VaultPath}.");
        }

        byte[]? keyfile = keyfilePath is null ? null : PrepareKeyfile(keyfilePath);
        var password = ConsoleIO.ReadNewSecret($"Nueva clave maestra (mín. {MinMasterLength} caracteres, Enter = volver): ", MinMasterLength);
        VaultSession session;
        try
        {
            Console.WriteLine("Creando... (unos segundos)");
            session = VaultSession.Create(config.VaultPath, password, keyfile, KdfParams.Default);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
            if (keyfile is not null)
            {
                CryptographicOperations.ZeroMemory(keyfile);
            }
        }

        config.KeyfilePath = keyfilePath;
        config.KeepCurrentPaths(); // al crear, las rutas de esta vez (aunque vengan de --vault o variables) quedan guardadas
        config.Save();
        IdleWatch.Start();

        Console.WriteLine();
        Console.WriteLine("¡Bóveda creada!");
        Console.WriteLine($"  Bóveda:        {config.VaultPath}");
        Console.WriteLine($"  Archivo llave: {keyfilePath ?? "(no usa)"}");
        Console.WriteLine();
        Console.WriteLine("Importante:");
        Console.WriteLine("  - Guarda copia de la bóveda y del archivo llave en lugares distintos.");
        Console.WriteLine("  - Sin la clave maestra o sin el archivo llave no se recupera nada.");
        return session;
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

    // ---------- abrir ----------

    /// <summary>Abre la bóveda. Si no se pasa la clave, la pide. La clave pasada se borra al terminar.</summary>
    public static VaultSession Unlock(AppConfig config, byte[]? typedPassword = null)
    {
        var path = config.VaultPath;
        if (!File.Exists(path))
        {
            throw new UrbiException($"No existe la bóveda en {path}. Créala con: urbikey init");
        }

        if (typedPassword is null)
        {
            UnlockGuard.WaitIfLocked(config);
        }
        var password = typedPassword ?? ConsoleIO.ReadSecret("Clave maestra: ");
        if (password.Length == 0)
        {
            throw new UrbiException("No escribiste la clave maestra.");
        }
        VaultSession session;
        try
        {
            Console.WriteLine("Abriendo...");
            session = VaultSession.Open(path, password, () => KeyDerivation.LoadKeyfile(config.KeyfilePath));
        }
        catch (WrongCredentialsException)
        {
            UnlockGuard.RecordFailure(config);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }

        // Desde aquí la bóveda está descifrada en memoria: cuenta el cierre por inactividad (también en el código del celular).
        IdleWatch.Start();
        try
        {
            CheckTotp(session);
        }
        catch (Exception ex)
        {
            session.Dispose();
            if (ex is not IdleTimeoutException)
            {
                IdleWatch.Stop();
            }
            if (ex is WrongCredentialsException)
            {
                UnlockGuard.RecordFailure(config);
            }
            throw;
        }
        UnlockGuard.RecordSuccess(config);
        return session;
    }

    private static void CheckTotp(VaultSession session)
    {
        var data = session.Data;
        if (data.TotpSecret is null)
        {
            return;
        }

        var secret = Base32.Decode(data.TotpSecret);
        try
        {
            for (var i = 0; i < MaxTotpTries; i++)
            {
                var code = ConsoleIO.ReadOptional("Código del celular (6 números) o código de rescate: ") ?? "";
                var now = DateTimeOffset.UtcNow;
                if (Totp.Match(secret, code, now) is { } step)
                {
                    if (Totp.AlreadyUsed(step, data.TotpLastStep, now))
                    {
                        Console.WriteLine("Ese código ya se usó. Espera a que el celular muestre uno nuevo.");
                        continue;
                    }
                    data.TotpLastStep = step;
                    session.Save(); // ese código ya no sirve
                    return;
                }
                if (RecoveryCodes.TryUse(data.RecoveryCodeHashes, code))
                {
                    session.Save(); // ese código ya no sirve
                    Console.WriteLine($"Entraste con un código de rescate. Te quedan {data.RecoveryCodeHashes.Count}.");
                    Console.WriteLine("Si perdiste el celular, ve a la opción 4 y apaga o vuelve a activar el código.");
                    return;
                }
                Console.WriteLine("Código incorrecto.");
            }
            throw new WrongCredentialsException("Demasiados intentos con el código del celular. Vuelve a abrir UrbiKey para intentar de nuevo.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    // ---------- credenciales ----------

    /// <summary>
    /// Pide los datos en orden: usuario, clave, web, notas. Devuelve false si no quiso reemplazar.
    /// Con askHow, pregunta "escribo yo / al azar" justo antes de pedir la clave.
    /// </summary>
    public static bool AddEntry(VaultSession session, string name, int? generateLength, bool askHow = false)
    {
        var existing = session.Data.Find(name);
        if (existing is not null && !ConsoleIO.Confirm($"'{existing.Name}' ya existe. ¿Reemplazar?"))
        {
            Console.WriteLine("Sin cambios.");
            return false;
        }

        var category = ReadCategory(session, existing?.Category, editing: false);
        var user = ConsoleIO.ReadOptional("Usuario (opcional, Enter para saltar): ");
        var email = ReadValidated("Correo electrónico (opcional, ej. nombre@correo.com): ", Validation.NormalizeEmail,
            "Ese correo no tiene un formato válido. Ejemplo: nombre@correo.com");
        var secret = askHow ? AskNewSecret(allowKeep: false)! : ReadEntrySecret(generateLength);
        var url = ReadValidated("Página web (opcional, ej. https://sitio.com): ", Validation.NormalizeUrl,
            "Esa página web no es válida. Ejemplo: https://sitio.com o sitio.com");
        var notes = ConsoleIO.ReadOptional("Notas (opcional): ");

        var now = DateTimeOffset.Now;
        if (existing is null)
        {
            session.Data.Entries.Add(new Entry
            {
                Name = name, Category = category, User = user, Email = email, Secret = secret, Url = url, Notes = notes,
                Created = now, Updated = now, SecretChanged = now,
            });
        }
        else
        {
            existing.Category = category;
            existing.User = user;
            existing.Email = email;
            existing.ChangeSecret(secret);
            existing.Url = url;
            existing.Notes = notes;
            existing.Updated = now;
        }
        session.Data.Entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        session.Save();
        Console.WriteLine($"Guardado: {name}");
        return true;
    }

    /// <summary>Cambia cualquier dato, nombre incluido. Enter deja cada dato como está.</summary>
    public static void EditEntry(VaultSession session, Entry entry)
    {
        Console.WriteLine($"Cambiar '{entry.Name}'. Enter = dejar igual. Un guion (-) = dejarlo vacío.\n");

        var name = ConsoleIO.ReadOptional($"Nombre [{entry.Name}]: ") ?? entry.Name;
        if (session.Data.Find(name) is { } other && !ReferenceEquals(other, entry))
        {
            throw new UrbiException($"Ya existe otra credencial llamada '{other.Name}'. Sin cambios.");
        }
        var category = ReadCategory(session, entry.Category, editing: true);
        var user = KeepOrChange("Usuario", entry.User);
        var email = KeepOrChange("Correo electrónico", entry.Email, Validation.NormalizeEmail,
            "Ese correo no tiene un formato válido. Ejemplo: nombre@correo.com");
        var secret = AskNewSecret(allowKeep: true) ?? entry.Secret;
        var url = KeepOrChange("Página web", entry.Url, Validation.NormalizeUrl,
            "Esa página web no es válida. Ejemplo: https://sitio.com o sitio.com");
        var notes = KeepOrChange("Notas", entry.Notes);

        entry.Name = name;
        entry.Category = category;
        entry.User = user;
        entry.Email = email;
        entry.ChangeSecret(secret);
        entry.Url = url;
        entry.Notes = notes;
        entry.Updated = DateTimeOffset.Now;
        session.Save();
        Console.WriteLine($"\nGuardado: {name}");
    }

    /// <summary>
    /// Categoría opcional: número de una existente o nombre nuevo.
    /// Al guardar, Enter = sin categoría. Al editar, Enter = igual y "-" = quitarla.
    /// </summary>
    private static string? ReadCategory(VaultSession session, string? current, bool editing)
    {
        var existing = session.Data.Categories();
        if (existing.Count > 0)
        {
            var list = string.Join("  ", existing.Select((c, i) => $"{i + 1}. {c}"));
            Console.WriteLine($"Categorías: {list}");
        }
        var prompt = editing
            ? $"Categoría [{current ?? "vacío"}] (número o nombre nuevo): "
            : "Categoría (opcional, ej. Trabajo, Bancos, VPN; número o nombre nuevo): ";
        var answer = ConsoleIO.ReadOptional(prompt);
        return answer switch
        {
            null => editing ? current : null,
            "-" => null,
            _ when int.TryParse(answer, out var n) && n >= 1 && n <= existing.Count => existing[n - 1],
            _ => existing.FirstOrDefault(c => string.Equals(c, answer, StringComparison.OrdinalIgnoreCase)) ?? answer,
        };
    }

    /// <summary>Enter = igual, "-" = vacío. Con normalize, repite hasta que el formato sea válido.</summary>
    private static string? KeepOrChange(string label, string? current,
        Func<string, string?>? normalize = null, string? error = null)
    {
        while (true)
        {
            var answer = ConsoleIO.ReadOptional($"{label} [{current ?? "vacío"}]: ");
            switch (answer)
            {
                case null:
                    return current;
                case "-":
                    return null;
            }
            if (normalize is null)
            {
                return answer;
            }
            if (normalize(answer) is { } clean)
            {
                return clean;
            }
            Console.WriteLine($"{error} (Enter = dejar igual)");
        }
    }

    /// <summary>Dato opcional con formato: Enter lo salta; si escribe algo, debe ser válido.</summary>
    private static string? ReadValidated(string prompt, Func<string, string?> normalize, string error)
    {
        while (true)
        {
            var answer = ConsoleIO.ReadOptional(prompt);
            if (answer is null)
            {
                return null;
            }
            if (normalize(answer) is { } clean)
            {
                return clean;
            }
            Console.WriteLine($"{error} (Enter = saltar)");
        }
    }

    /// <summary>Pregunta cómo poner la clave y la pide enseguida. Null = dejar la que tiene.</summary>
    private static string? AskNewSecret(bool allowKeep)
    {
        Console.WriteLine("\n¿La clave?");
        var options = new List<string>();
        if (allowKeep) options.Add("Dejar la que tiene");
        options.Add("La escribo yo");
        options.Add("Créala tú al azar (24 caracteres)");
        for (var i = 0; i < options.Count; i++)
        {
            Console.WriteLine($"  {i + 1}. {options[i]}");
        }
        Console.WriteLine("  0. Volver sin guardar");

        // Al editar, Enter deja la clave igual (como en el resto de la edición); al guardar una nueva, Enter = volver.
        var prompt = allowKeep
            ? "Escribe el número (Enter = dejar la que tiene, 0 = volver): "
            : "Escribe el número (0 o Enter = volver): ";
        while (true)
        {
            var answer = ConsoleIO.ReadOptional(prompt);
            if (answer is null && allowKeep)
            {
                Console.WriteLine();
                return null;
            }
            if (answer is null or "0")
            {
                throw new CancelledException(); // todavía no se cambió nada: AddEntry y EditEntry guardan al final
            }
            var index = int.TryParse(answer, out var n) ? n - 1 : -1;
            if (index < 0 || index >= options.Count)
            {
                Console.WriteLine($"Número no válido. Elige entre 1 y {options.Count}, o 0 para volver.");
                continue;
            }

            var chosen = options[index];
            string? secret = chosen switch
            {
                "Dejar la que tiene" => null,
                "La escribo yo" => ReadEntrySecret(null),
                _ => ReadEntrySecret(24),
            };
            Console.WriteLine();
            return secret;
        }
    }

    private static string ReadEntrySecret(int? generateLength)
    {
        if (generateLength is { } length)
        {
            Console.WriteLine($"Clave generada al azar ({length} caracteres).");
            return PasswordGenerator.Generate(length);
        }

        var bytes = ConsoleIO.ReadNewSecret("Clave a guardar (Enter = volver): ", 1);
        try
        {
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public static void PrintEntry(Entry entry)
    {
        Console.WriteLine($"Nombre:  {entry.Name}");
        if (entry.Category is not null) Console.WriteLine($"Grupo:   {entry.Category}");
        if (entry.User is not null) Console.WriteLine($"Usuario: {entry.User}");
        if (entry.Email is not null) Console.WriteLine($"Correo:  {entry.Email}");
        if (entry.Url is not null) Console.WriteLine($"Web:     {entry.Url}");
        if (entry.Notes is not null) Console.WriteLine($"Notas:   {entry.Notes}");
    }

    /// <summary>Tabla numerada. Con max, muestra solo las primeras.</summary>
    public static void ListEntries(IReadOnlyList<Entry> entries, int? max = null)
    {
        if (entries.Count == 0)
        {
            Console.WriteLine("No hay credenciales para mostrar.");
            return;
        }

        var shown = max is { } m ? entries.Take(m).ToList() : [.. entries];
        var numWidth = entries.Count.ToString().Length + 1;
        var nameWidth = Math.Max(6, shown.Max(e => e.Name.Length));
        var userWidth = Math.Max(7, shown.Max(e => e.User?.Length ?? 0));
        var withCategory = shown.Any(e => e.Category is not null);
        var catWidth = withCategory ? Math.Max(5, shown.Max(e => e.Category?.Length ?? 0)) : 0;
        string Cat(string? c) => withCategory ? $"{(c ?? "").PadRight(catWidth)}  " : "";

        Console.WriteLine($"{"#".PadRight(numWidth)} {"Nombre".PadRight(nameWidth)}  {Cat(withCategory ? "Grupo" : null)}{"Usuario".PadRight(userWidth)}  Usos  Web");
        Console.WriteLine($"{new string('-', numWidth)} {new string('-', nameWidth)}  {Cat(withCategory ? new string('-', catWidth) : null)}{new string('-', userWidth)}  ----  ---");
        for (var i = 0; i < shown.Count; i++)
        {
            var e = shown[i];
            Console.WriteLine($"{(i + 1).ToString().PadRight(numWidth)} {e.Name.PadRight(nameWidth)}  {Cat(e.Category)}{(e.User ?? "").PadRight(userWidth)}  {e.UseCount,4}  {e.Url}");
        }

        var hidden = entries.Count - shown.Count;
        Console.WriteLine(hidden > 0
            ? $"\n... y {hidden} más. Escribe parte del nombre para buscar."
            : $"\n{entries.Count} credencial(es). Las más usadas van primero.");
    }

    /// <summary>Suma un uso y guarda, para ordenar la lista por lo que más consultas.</summary>
    public static void RecordUse(VaultSession session, Entry entry)
    {
        entry.MarkUsed();
        session.Save();
    }

    public static bool RemoveEntry(VaultSession session, Entry entry)
    {
        if (!ConsoleIO.Confirm($"¿Borrar '{entry.Name}'? No se puede deshacer"))
        {
            Console.WriteLine("Sin cambios.");
            return false;
        }
        session.Data.Entries.Remove(entry);
        session.Save();
        Console.WriteLine($"Borrado: {entry.Name}");
        return true;
    }

    // ---------- portapapeles ----------

    private static string? _onClipboard;
    private static bool _exitHooked;

    /// <summary>Se guardan para que no las recoja el recolector de basura (eso las desactivaría).</summary>
    private static readonly List<PosixSignalRegistration> ExitSignals = [];

    /// <summary>Pone el texto en el portapapeles y se asegura de borrarlo aunque se cierre el programa.</summary>
    private static void PutOnClipboard(string text)
    {
        HookExit();
        Clipboard.SetText(text);
        Volatile.Write(ref _onClipboard, text);
    }

    /// <summary>
    /// Borra el portapapeles si el programa se cierra antes de los 20 s:
    /// Ctrl+C, la X de la ventana (SIGHUP = CTRL_CLOSE_EVENT en Windows) o apagar / cerrar sesión (SIGTERM).
    /// </summary>
    private static void HookExit()
    {
        if (_exitHooked)
        {
            return;
        }
        _exitHooked = true;
        Console.CancelKeyPress += (_, _) => ClearClipboardOnExit();
        foreach (var signal in new[] { PosixSignal.SIGHUP, PosixSignal.SIGTERM })
        {
            try
            {
                ExitSignals.Add(PosixSignalRegistration.Create(signal, _ => ClearClipboardOnExit()));
            }
            catch (PlatformNotSupportedException)
            {
                // Sin esa señal en este sistema: queda Ctrl+C y la cuenta de 20 s.
            }
        }
    }

    /// <summary>Copia, espera 20 s (o una tecla) y borra el portapapeles.</summary>
    public static void CopyWithTimeout(string text, string label)
    {
        PutOnClipboard(text);

        var canSkip = !Console.IsInputRedirected;
        var hint = canSkip ? "cualquier tecla para borrar ya" : "Ctrl+C para borrar ya";
        for (var tenths = ClipboardSeconds * 10; tenths > 0; tenths--)
        {
            if (tenths % 10 == 0)
            {
                Console.Write($"\r{label} copiada. Pégala donde la necesites. Se borra en {tenths / 10,2} s ({hint})  ");
            }
            if (canSkip && Console.KeyAvailable)
            {
                Console.ReadKey(intercept: true);
                break;
            }
            Thread.Sleep(100);
        }
        ClearClipboard();
        Console.WriteLine($"\r{label} borrada del portapapeles.".PadRight(100));
    }

    /// <summary>Copia el usuario; al presionar Enter, copia la clave (20 s). Útil para iniciar sesión.</summary>
    public static void CopyUserThenSecret(Entry entry)
    {
        var user = entry.User ?? entry.Email;
        if (user is null)
        {
            Console.WriteLine("Esta credencial no tiene usuario ni correo. Copio solo la clave.");
            CopyWithTimeout(entry.Secret, "Clave");
            return;
        }

        PutOnClipboard(user);
        Console.WriteLine("Paso 1: usuario copiado. Pégalo con Ctrl+V.");
        Console.Write("Paso 2: cuando lo hayas pegado, presiona Enter para copiar la clave...");
        ConsoleIO.WaitForEnter(); // si fueron 5 minutos sin uso, corta aquí y no copia la clave
        ClearClipboard();
        CopyWithTimeout(entry.Secret, "Clave");
    }

    /// <summary>Muestra las claves anteriores (sin la clave) y deja copiar una.</summary>
    public static void ShowHistory(Entry entry)
    {
        if (entry.History.Count == 0)
        {
            Console.WriteLine("Esta credencial no tiene claves anteriores.");
            Console.WriteLine("Se guardan las últimas 3 cada vez que cambias la clave.");
            return;
        }

        Console.WriteLine($"Claves anteriores de '{entry.Name}' (la más reciente primero):\n");
        for (var i = 0; i < entry.History.Count; i++)
        {
            var old = entry.History[i];
            Console.WriteLine($"  {i + 1}. usada hasta {old.Until.LocalDateTime:dd/MM/yyyy HH:mm}  ({old.Secret.Length} caracteres)");
        }
        var answer = ConsoleIO.ReadOptional("\n¿Cuál copiar? Número (Enter = volver): ");
        if (int.TryParse(answer, out var n) && n >= 1 && n <= entry.History.Count)
        {
            CopyWithTimeout(entry.History[n - 1].Secret, "Clave anterior");
        }
    }

    /// <summary>Borra el portapapeles si todavía tiene lo que copió UrbiKey.</summary>
    public static void ClearClipboard()
    {
        if (Volatile.Read(ref _onClipboard) is { } text)
        {
            Clipboard.ClearIfEquals(text);
            Interlocked.CompareExchange(ref _onClipboard, null, text);
        }
    }

    /// <summary>Al cerrarse el programa no hay a quién mostrarle un error: si el portapapeles está ocupado, se sigue.</summary>
    private static void ClearClipboardOnExit()
    {
        try
        {
            ClearClipboard();
        }
        catch (UrbiException)
        {
            // Otro programa tiene el portapapeles abierto; no se puede hacer más al cerrar.
        }
    }

    // ---------- clave maestra ----------

    public static void ChangePassword(VaultSession session, AppConfig config)
    {
        var newPassword = ConsoleIO.ReadNewSecret($"Nueva clave maestra (mín. {MinMasterLength} caracteres, Enter = volver): ", MinMasterLength);
        byte[]? keyfile = session.UsesKeyfile ? KeyDerivation.LoadKeyfile(config.KeyfilePath) : null;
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
        Console.WriteLine("""

            Clave maestra cambiada.

            ¡IMPORTANTE! Tus respaldos viejos NO cambiaron: siguen abriendo con la
            clave maestra VIEJA (y el mismo archivo llave).
            Si cambiaste la clave porque alguien pudo verla:
              1. Haz un respaldo nuevo ahora.
              2. Borra las carpetas de respaldo viejas (Respaldo_<fecha>).
            """);
        Tools.OfferBackup(session, config);
    }

    // ---------- código del celular ----------

    public static void TotpOn(VaultSession session)
    {
        if (session.Data.TotpSecret is not null)
        {
            Console.WriteLine("El código del celular ya está activo.");
            return;
        }

        var secret = Totp.NewSecret();
        try
        {
            var base32 = Base32.Encode(secret);
            if (!Console.IsOutputRedirected)
            {
                Theme.Clear();
            }
            Console.WriteLine("Abre Google Authenticator o Microsoft Authenticator en tu celular.");
            Console.WriteLine("Toca '+' y elige 'Escanear código QR'. Apunta la cámara a este código:");
            Console.WriteLine();
            QrConsole.Print(Totp.BuildUri(base32, Environment.UserName));
            Console.WriteLine();
            Console.WriteLine("¿No lee el QR? Agranda la ventana, o elige 'Ingresar clave de configuración':");
            Console.WriteLine($"  Cuenta: UrbiKey   Clave: {Group(base32)}   Tipo: Basada en el tiempo");
            Console.WriteLine();

            for (var i = 0; i < MaxTotpTries; i++)
            {
                var code = ConsoleIO.ReadOptional("Escribe el código que muestra el celular: ") ?? "";
                if (Totp.Match(secret, code, DateTimeOffset.UtcNow) is { } step)
                {
                    session.Data.TotpSecret = base32;
                    session.Data.TotpLastStep = step; // el de la activación tampoco sirve para entrar
                    var codes = ReplaceRecoveryCodes(session);
                    if (!Console.IsOutputRedirected)
                    {
                        Theme.Clear(); // quita el QR y la clave TOTP de la pantalla
                    }
                    Console.WriteLine("Código del celular activado. Se pedirá cada vez que abras la bóveda.\n");
                    ShowRecoveryCodes(codes);
                    return;
                }
                Console.WriteLine("Código incorrecto.");
            }
            throw new UrbiException("No se activó. Revisa que la hora del celular y del PC estén bien.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    public static void TotpOff(VaultSession session)
    {
        if (session.Data.TotpSecret is null)
        {
            Console.WriteLine("El código del celular no está activo.");
            return;
        }
        session.Data.TotpSecret = null;
        session.Data.TotpLastStep = null;
        session.Data.RecoveryCodeHashes.Clear();
        session.Save();
        Console.WriteLine("Código del celular desactivado. Ya puedes borrar la cuenta UrbiKey del autenticador.");
    }

    // ---------- códigos de rescate ----------

    /// <summary>Crea 8 códigos nuevos, borra los viejos y guarda. Devuelve los códigos en texto para mostrarlos una vez.</summary>
    public static List<string> ReplaceRecoveryCodes(VaultSession session)
    {
        var codes = RecoveryCodes.Generate();
        session.Data.RecoveryCodeHashes = [.. codes.Select(RecoveryCodes.Hash)];
        session.Save();
        return codes;
    }

    public static void ShowRecoveryCodes(List<string> codes)
    {
        Console.WriteLine("CÓDIGOS DE RESCATE - anótalos en papel AHORA");
        Console.WriteLine("Sirven para entrar si pierdes el celular. Cada uno sirve una sola vez.\n");
        for (var i = 0; i < codes.Count; i += 2)
        {
            var second = i + 1 < codes.Count ? $"    {i + 2}. {codes[i + 1]}" : "";
            Console.WriteLine($"  {i + 1}. {codes[i]}{second}");
        }
        Console.WriteLine();
        Console.WriteLine("No los guardes en este PC ni en el celular. No se vuelven a mostrar.");
        Console.WriteLine("Si los pierdes, crea nuevos desde la opción 4 (los viejos dejan de servir).");
        Console.Write("\nCuando los tengas anotados, presiona Enter...");
        ConsoleIO.WaitForEnter(); // si pasan 5 minutos, se cierra y se borran de la pantalla
        if (!Console.IsOutputRedirected)
        {
            Theme.Clear(); // que no queden en pantalla
        }
    }

    private static string Group(string text) =>
        string.Join(' ', Enumerable.Range(0, (text.Length + 3) / 4).Select(i => text.Substring(i * 4, Math.Min(4, text.Length - i * 4))));
}
