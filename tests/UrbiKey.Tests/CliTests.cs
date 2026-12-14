using System.Diagnostics;
using System.Text;
using UrbiKey.Crypto;
using UrbiKey.Vault;

namespace UrbiKey.Tests;

/// <summary>Corre el urbikey.exe real con entrada por tubería.</summary>
public sealed class CliTests : IDisposable
{
    private const string Master = "clave-de-prueba-123";
    private static readonly KdfParams Fast = new(KdfParams.MinMemoryKiB, 1, 1);
    private readonly string _home = Path.Combine(Path.GetTempPath(), "urbikey-cli-" + Guid.NewGuid().ToString("N"));
    private string VaultPath => Path.Combine(_home, "urbi.keys");

    private (int Exit, string Out) Run(string args, params string[] input) => RunWithEnv([], args, input);

    private (int Exit, string Out) RunWithEnv(Dictionary<string, string> env, string args, params string[] input)
    {
        var psi = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "urbikey.exe"), args)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.Environment["URBIKEY_HOME"] = _home;
        foreach (var (name, value) in env)
        {
            psi.Environment[name] = value;
        }
        using var p = Process.Start(psi)!;
        foreach (var line in input)
        {
            p.StandardInput.WriteLine(line);
        }
        p.StandardInput.Close();
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(30_000))
        {
            p.Kill();
            throw new TimeoutException("urbikey no terminó.");
        }
        return (p.ExitCode, outTask.Result + errTask.Result);
    }

    private byte[] CreateVaultWithTotp()
    {
        var secret = Totp.NewSecret();
        using var s = VaultSession.Create(VaultPath, Encoding.UTF8.GetBytes(Master), null, Fast);
        s.Data.TotpSecret = Base32.Encode(secret);
        s.Data.Entries.Add(new Entry { Name = "correo", User = "maria", Secret = "MiSecreto#1" });
        s.Save();
        return secret;
    }

    private void CreateVaultWithoutTotp()
    {
        using var s = VaultSession.Create(VaultPath, Encoding.UTF8.GetBytes(Master), null, Fast);
        s.Data.Entries.Add(new Entry { Name = "correo", User = "maria", Secret = "MiSecreto#1" });
        s.Save();
    }

    private long _lastStep = long.MinValue;

    /// <summary>
    /// Código del celular válido y sin usar. Desde 1.9.3 cada código sirve una sola vez, así que cada llamada da
    /// el siguiente paso de 30 s (dentro del margen de ±1). Alcanza para dos aperturas seguidas en la misma prueba.
    /// </summary>
    private string CurrentCode(byte[] secret)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / Totp.StepSeconds;
        _lastStep = Math.Max(now, _lastStep + 1);
        return Totp.Compute(secret, _lastStep);
    }

    [Fact]
    public void Opens_with_right_phone_code()
    {
        var secret = CreateVaultWithTotp();

        var (exit, output) = Run("get correo --show", Master, CurrentCode(secret));

        Assert.Equal(0, exit);
        Assert.Contains("MiSecreto#1", output);
    }

    [Fact]
    public void Refuses_wrong_phone_code_three_times()
    {
        CreateVaultWithTotp();

        var (exit, output) = Run("get correo --show", Master, "000000", "000000", "000000");

        Assert.Equal(2, exit);
        Assert.DoesNotContain("MiSecreto#1", output);
        Assert.Contains("Demasiados intentos", output);
    }

    [Fact]
    public void Totp_off_removes_the_phone_code()
    {
        var secret = CreateVaultWithTotp();

        Assert.Equal(0, Run("totp off", Master, CurrentCode(secret)).Exit);
        var (exit, output) = Run("totp status", Master);

        Assert.Equal(0, exit);
        Assert.Contains("apagado", output);
    }

    [Fact]
    public void Init_add_list_flow_with_keyfile()
    {
        var keyfile = Path.Combine(_home, "usb", "urbi.keyfile");

        Assert.Equal(0, Run($"init --keyfile \"{keyfile}\"", Master, Master).Exit);
        Assert.Equal(0, Run("add banco", Master, "", "yo", "", "Clave#Banco1", "Clave#Banco1", "", "").Exit);
        var (exit, output) = Run("list", Master);

        Assert.Equal(0, exit);
        Assert.Contains("banco", output);
        Assert.DoesNotContain("Clave#Banco1", output);
        Assert.True(File.Exists(keyfile));

        File.Delete(keyfile);
        var (noKeyExit, noKeyOut) = Run("list", Master);
        Assert.Equal(2, noKeyExit);
        Assert.Contains("archivo llave", noKeyOut);
    }

    [Fact]
    public void Guided_menu_first_time_then_daily_use()
    {
        // Paso 1: 1 = carpeta sugerida. Paso 2: [USBs...], misma carpeta, otra, sin llave.
        var sameFolderOption = UsbCount() + 1;

        var (firstExit, firstOut) = Run("",
            "s", "1", sameFolderOption.ToString(), Master, Master, "",   // primera vez
            "2", "correo", "", "maria", "", "1", "MiSecreto#1", "MiSecreto#1", "", "", "", // nombre, usuario, correo, tipo, clave x2, web, notas, pausa
            "0");                                                          // salir

        Assert.Equal(0, firstExit);
        Assert.Contains("primera vez", firstOut);
        Assert.Contains("Guardado: correo", firstOut);
        var dataDir = Path.Combine(_home, "UrbiKey");
        Assert.True(File.Exists(Path.Combine(dataDir, "urbi.keys")));
        Assert.True(File.Exists(Path.Combine(dataDir, "urbi.keyfile")));

        var (dailyExit, dailyOut) = Run("",
            "?", "",                 // ver la guía sin gastar intento
            Master,
            "1", "1", "4", "",       // mis credenciales -> la 1 -> ver clave
            "0");

        Assert.Equal(0, dailyExit);
        Assert.Contains("Hola de nuevo", dailyOut);
        Assert.Contains("LA PRIMERA VEZ", dailyOut);
        Assert.Contains("MiSecreto#1", dailyOut);
        Assert.Contains("Bóveda cerrada", dailyOut);
    }

    [Fact]
    public void Guided_menu_empty_enter_asks_again_without_crash()
    {
        var secret = CreateVaultWithTotp();

        var (exit, output) = Run("", "", "", Master, CurrentCode(secret), "0");

        Assert.Equal(0, exit);
        Assert.Contains("No escribiste nada", output);
        Assert.DoesNotContain("Intento 1 de 3", output);
        Assert.DoesNotContain("Unhandled", output);
        Assert.Contains("Bóveda abierta", output);
    }

    [Fact]
    public void Command_with_empty_password_gives_clear_error()
    {
        CreateVaultWithTotp();

        var (exit, output) = Run("list", "");

        Assert.Equal(2, exit);
        Assert.Contains("No escribiste la clave maestra", output);
        Assert.DoesNotContain("Unhandled", output);
    }

    [Fact]
    public void Guided_menu_search_by_text_and_count_uses()
    {
        var secret = CreateVaultWithTotp();

        // 1 = mis credenciales; "corr" = buscar; da una sola -> 3 = ver clave
        var (exit, output) = Run("", Master, CurrentCode(secret), "1", "corr", "4", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Encontré: correo", output);
        Assert.Contains("MiSecreto#1", output);

        using var opened = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []);
        Assert.Equal(1, opened.Data.Find("correo")!.UseCount);
    }

    [Fact]
    public void Number_out_of_range_is_not_searched_as_text()
    {
        // Caso real: el usuario tiene un "3" y antes la búsqueda lo encontraba.
        var secret = CreateVaultWithTotp();
        using (var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []))
        {
            s.Data.Find("correo")!.User = "jedkpe@348E436";
            s.Save();
        }

        // 1 = mis credenciales; "3" no existe; Enter = volver; 0 = salir
        var (exit, output) = Run("", Master, CurrentCode(secret), "1", "3", "", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("No existe el número 3", output);
        Assert.DoesNotContain("Encontré:", output);
    }

    [Fact]
    public void Entry_menu_deletes_only_after_confirm()
    {
        var secret = CreateVaultWithTotp();

        // 1 -> la 1 -> 5 borrar -> "n" no confirmar
        Run("", Master, CurrentCode(secret), "1", "1", "7", "n", "", "0");
        using (var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []))
        {
            Assert.NotNull(s.Data.Find("correo"));
        }

        // ahora sí confirmar
        Run("", Master, CurrentCode(secret), "1", "1", "7", "s", "", "0");
        using var after = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []);
        Assert.Null(after.Data.Find("correo"));
    }

    [Fact]
    public void Qr_renders_with_blocks()
    {
        var sw = new StringWriter();
        var original = Console.Out;
        Console.SetOut(sw);
        try
        {
            UrbiKey.Cli.QrConsole.Print("otpauth://totp/UrbiKey:test?secret=ABCDEFGHIJKLMNOP&issuer=UrbiKey");
        }
        finally
        {
            Console.SetOut(original);
        }
        var text = sw.ToString();
        Assert.Contains('█', text);
        Assert.True(text.Split('\n').Length > 15);
    }

    [Fact]
    public void Recovery_code_opens_once_without_phone()
    {
        CreateVaultWithTotp();
        var codes = RecoveryCodes.Generate();
        using (var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []))
        {
            s.Data.RecoveryCodeHashes = [.. codes.Select(RecoveryCodes.Hash)];
            s.Save();
        }

        var (exit, output) = Run("get correo --show", Master, codes[0]);
        Assert.Equal(0, exit);
        Assert.Contains("Te quedan 7", output);
        Assert.Contains("MiSecreto#1", output);

        var (againExit, againOut) = Run("get correo --show", Master, codes[0], codes[0], codes[0]);
        Assert.Equal(2, againExit);
        Assert.DoesNotContain("MiSecreto#1", againOut);
    }

    [Fact]
    public void Edit_can_rename_and_keep_secret()
    {
        var secret = CreateVaultWithTotp();

        // 1 -> la 1 -> 4 cambiar: nombre nuevo, usuario igual, 1 = dejar clave, web nueva, notas "-" (vacío)
        var (exit, output) = Run("", Master, CurrentCode(secret),
            "1", "1", "5", "Correo Personal", "", "", "", "1", "https://mail.test", "-", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Guardado: Correo Personal", output);
        using var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []);
        Assert.Null(s.Data.Find("correo"));
        var e = s.Data.Find("correo personal")!;
        Assert.Equal("MiSecreto#1", e.Secret);
        Assert.Equal("maria", e.User);
        Assert.Equal("https://mail.test/", e.Url);
        Assert.Null(e.Notes);
    }

    [Fact]
    public void Add_asks_again_on_bad_email_and_url()
    {
        var secret = CreateVaultWithTotp();

        var (exit, output) = Run("", Master, CurrentCode(secret),
            "2", "github", "", "",
            "maria@", "maria@correo.com",           // correo malo, luego bueno
            "1", "Clave#1", "Clave#1",
            "no es web", "github.com",              // web mala, luego buena (sin https)
            "", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Ese correo no tiene un formato válido", output);
        Assert.Contains("Esa página web no es válida", output);
        using var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []);
        var e = s.Data.Find("github")!;
        Assert.Equal("maria@correo.com", e.Email);
        Assert.Equal("https://github.com/", e.Url);
    }

    [Fact]
    public void Edit_refuses_name_of_another_entry()
    {
        var secret = CreateVaultWithTotp();
        using (var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []))
        {
            s.Data.Entries.Add(new Entry { Name = "banco", Secret = "x" });
            s.Save();
        }

        var (_, output) = Run("", Master, CurrentCode(secret), "1", "correo", "5", "banco", "", "0");

        Assert.Contains("Ya existe otra credencial llamada 'banco'", output);
    }

    [Fact]
    public void Version_shows_in_banner_and_command()
    {
        var (_, output) = Run("version");
        Assert.Matches(@"UrbiKey v\d+\.\d+\.\d+", output);
    }

    private static int UsbCount() =>
        DriveInfo.GetDrives().Count(d => d.DriveType == DriveType.Removable && d.IsReady);

    [Fact]
    public void Guided_first_time_with_two_custom_folders()
    {
        var vaultBase = Path.Combine(_home, "discoD");
        var keyBase = Path.Combine(_home, "usbE");
        var otherFolderOption = UsbCount() + 2;

        var (exit, output) = Run("",
            "s",
            "2", vaultBase,                               // bóveda en carpeta propia
            otherFolderOption.ToString(), keyBase,         // llave en otra carpeta
            Master, Master, "",
            "0");

        Assert.Equal(0, exit);
        Assert.Contains("PASO 3 de 3", output);
        Assert.True(File.Exists(Path.Combine(vaultBase, "UrbiKey", "urbi.keys")));
        Assert.True(File.Exists(Path.Combine(keyBase, "UrbiKey", "urbi.keyfile")));

        // La siguiente vez la encuentra sola por config.json
        var (again, againOut) = Run("", Master, "0");
        Assert.Equal(0, again);
        Assert.Contains(Path.Combine(vaultBase, "UrbiKey", "urbi.keys"), againOut);
    }

    [Fact]
    public void Folder_named_urbikey_is_not_doubled()
    {
        Assert.Equal(@"D:\urbikey", UrbiKey.Cli.AppConfig.UrbiKeyFolder(@"D:\urbikey"));
        Assert.Equal(@"E:\UrbiKey", UrbiKey.Cli.AppConfig.UrbiKeyFolder(@"E:\"));
        Assert.Equal(@"D:\Respaldos\UrbiKey", UrbiKey.Cli.AppConfig.UrbiKeyFolder(@"D:\Respaldos"));
    }

    [Fact]
    public void Guided_menu_gives_three_tries()
    {
        CreateVaultWithTotp();

        var (exit, output) = Run("", "mala-1", "", "mala-2", "", "mala-3", "");

        Assert.Equal(0, exit);
        Assert.Contains("Intento 1 de 3", output);
        Assert.Contains("Se acabaron los intentos", output);
    }

    private static string OtherFolderOption() => (UsbCount() + 1).ToString();

    [Fact]
    public void Edit_with_new_secret_keeps_old_one_in_history()
    {
        var secret = CreateVaultWithTotp();

        // 1 -> la 1 -> 5 cambiar: nombre igual, grupo "Trabajo", usuario igual, correo igual, 2 = la escribo yo
        Run("", Master, CurrentCode(secret),
            "1", "1", "5", "", "Trabajo", "", "", "2", "Nueva#Clave2", "Nueva#Clave2", "", "", "", "0");

        using var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []);
        var e = s.Data.Find("correo")!;
        Assert.Equal("Nueva#Clave2", e.Secret);
        Assert.Equal("Trabajo", e.Category);
        Assert.Equal("MiSecreto#1", Assert.Single(e.History).Secret);
    }

    [Fact]
    public void Menu_review_lists_weak_password()
    {
        var secret = CreateVaultWithTotp();
        using (var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []))
        {
            s.Data.Entries.Add(new Entry { Name = "wifi", Secret = "123" });
            s.Save();
        }

        var (exit, output) = Run("", Master, CurrentCode(secret), "6", "", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Débil", output);
        Assert.Contains("wifi", output);
        Assert.Contains("muy corta", output);
    }

    [Fact]
    public void Menu_browse_by_group()
    {
        var secret = CreateVaultWithTotp();
        using (var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []))
        {
            s.Data.Find("correo")!.Category = "Trabajo";
            s.Data.Entries.Add(new Entry { Name = "banco", Secret = "x", Category = "Bancos" });
            s.Save();
        }

        // 7 -> grupos en orden: 1 Bancos, 2 Trabajo -> la 1 -> 4 ver clave
        var (exit, output) = Run("", Master, CurrentCode(secret), "7", "2", "1", "4", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Trabajo (1)", output);
        Assert.Contains("MiSecreto#1", output);
    }

    [Fact]
    public void Menu_backup_copies_vault_and_checks_it()
    {
        var secret = CreateVaultWithTotp();
        var dest = Path.Combine(_home, "respaldos");

        var (exit, output) = Run("", Master, CurrentCode(secret), "9", OtherFolderOption(), dest, "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Respaldo listo", output);
        var copy = Directory.GetFiles(Path.Combine(dest, "UrbiKey"), "urbi.keys", SearchOption.AllDirectories);
        Assert.Equal(File.ReadAllBytes(VaultPath), File.ReadAllBytes(Assert.Single(copy)));
    }

    [Fact]
    public void Menu_move_vault_updates_config()
    {
        var secret = CreateVaultWithTotp();
        var dest = Path.Combine(_home, "nuevo");

        var (exit, _) = Run("", Master, CurrentCode(secret), "M", "1", OtherFolderOption(), dest, "s", "", "0");

        Assert.Equal(0, exit);
        var moved = Path.Combine(dest, "UrbiKey", "urbi.keys");
        Assert.True(File.Exists(moved));
        Assert.False(File.Exists(VaultPath));

        var (again, againOut) = Run("", Master, CurrentCode(secret), "0");
        Assert.Equal(0, again);
        Assert.Contains(moved, againOut);
        Assert.Contains("Bóveda abierta", againOut);
    }

    [Fact]
    public void Menu_import_from_browser_csv_always_deletes_it()
    {
        var secret = CreateVaultWithTotp();
        var csv = Path.Combine(_home, "Chrome Passwords.csv");
        File.WriteAllText(csv,
            "name,url,username,password,note\n" +
            "github.com,https://github.com/login,maria@correo.com,Gh#Clave1,\n" +
            "correo,https://mail.test,maria,MiSecreto#1,repetida? no: otra url\n" +
            "\"Banco, S.A.\",https://banco.test,yo,\"con \"\"comillas\"\"\",\"línea1\nlínea2\"\n");

        var (exit, output) = Run("", Master, CurrentCode(secret), "8", "1", $"\"{csv}\"", "BORRAR", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Nuevas:            3", output);
        Assert.False(File.Exists(csv));
        using var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []);
        Assert.Equal("maria@correo.com", s.Data.Find("github.com")!.Email);
        Assert.Equal("con \"comillas\"", s.Data.Find("Banco, S.A.")!.Secret);
        Assert.NotNull(s.Data.Find("correo (2)"));
        Assert.Equal("Navegador", s.Data.Find("github.com")!.Category);
    }

    [Fact]
    public void Failed_attempts_are_counted_and_reset()
    {
        CreateVaultWithTotp();
        var configPath = Path.Combine(_home, "config.json");

        Run("list", "mala-clave-1");
        Assert.Contains("\"failedAttempts\": 1", File.ReadAllText(configPath));

        // segundo fallo: el siguiente intento espera 5 s. Fallar el código del celular también cuenta.
        Run("list", "mala-clave-2");
        var sw = Stopwatch.StartNew();
        var (exit, output) = Run("list", Master, "000000", "000000", "000000");
        Assert.Equal(2, exit);
        Assert.Contains("espera un momento", output);
        Assert.True(sw.Elapsed >= TimeSpan.FromSeconds(4));
        Assert.Contains("\"failedAttempts\": 3", File.ReadAllText(configPath));
    }

    [Fact]
    public void Right_password_resets_failed_attempts()
    {
        var secret = CreateVaultWithTotp();
        var configPath = Path.Combine(_home, "config.json");

        Run("list", "mala-clave-1");
        var (exit, _) = Run("list", Master, CurrentCode(secret));

        Assert.Equal(0, exit);
        Assert.Contains("\"failedAttempts\": 0", File.ReadAllText(configPath));
    }

    [Fact]
    public void Menu_T_toggles_theme_and_saves_it()
    {
        // Sin código del celular: son 3 aperturas seguidas y cada código sirve una sola vez.
        CreateVaultWithoutTotp();
        var configPath = Path.Combine(_home, "config.json");

        // Una T sola no cambia nada
        Run("", Master, "T", "0");
        Assert.True(!File.Exists(configPath) || !File.ReadAllText(configPath).Contains("\"themeName\": \"azul\""));

        // Ctrl+T: crema (por defecto) -> azul -> gris
        const string CtrlT = "\u0014";
        var (_, first) = Run("", Master, CtrlT, "", "0");
        Assert.Contains("fondo: Azul niebla", first);
        Assert.Contains("\"themeName\": \"azul\"", File.ReadAllText(configPath));

        var (_, second) = Run("", Master, CtrlT, "", "0");
        Assert.Contains("fondo: Gris perla", second);
        Assert.Contains("\"themeName\": \"gris\"", File.ReadAllText(configPath));
    }

    [Fact]
    public void Ctrl_T_at_password_changes_theme_without_spending_a_try()
    {
        var secret = CreateVaultWithTotp();
        var configPath = Path.Combine(_home, "config.json");

        var (exit, output) = Run("", "\u0014", "\u0014", Master, CurrentCode(secret), "0");

        Assert.Equal(0, exit);
        Assert.DoesNotContain("Intento 1 de 3", output);
        Assert.Contains("fondo: Gris perla", output);
        Assert.Contains("\"themeName\": \"gris\"", File.ReadAllText(configPath));
    }

    [Fact]
    public void Phone_code_works_only_once()
    {
        var secret = CreateVaultWithTotp();
        var code = CurrentCode(secret);

        Assert.Equal(0, Run("list", Master, code).Exit);
        var (exit, output) = Run("list", Master, code, code, code);

        Assert.Equal(2, exit);
        Assert.Contains("Ese código ya se usó", output);
        Assert.DoesNotContain("correo", output);
    }

    [Fact]
    public void Paths_from_env_or_options_are_not_saved_in_config()
    {
        CreateVaultWithTotp();
        var other = Path.Combine(_home, "otra", "urbi.keys");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        using (VaultSession.Create(other, Encoding.UTF8.GetBytes(Master), null, Fast))
        {
        }
        var env = new Dictionary<string, string> { ["URBIKEY_VAULT"] = other };
        var configPath = Path.Combine(_home, "config.json");

        // Fallar la clave graba el contador en config.json: antes grababa también la ruta de la variable o de --vault.
        RunWithEnv(env, "list", "mala-clave-1");
        Run($"list --vault \"{other}\"", "mala-clave-2");
        Assert.Contains("\"failedAttempts\": 2", File.ReadAllText(configPath));
        Assert.DoesNotContain("otra", File.ReadAllText(configPath));

        // La variable sí manda en esa ejecución: abre la otra bóveda (vacía, sin código del celular).
        var (exit, output) = RunWithEnv(env, "list", Master);
        Assert.Equal(0, exit);
        Assert.DoesNotContain("correo", output);
        Assert.DoesNotContain("otra", File.ReadAllText(configPath));
    }

    [Fact]
    public void Damaged_config_uses_backup_or_explains()
    {
        var secret = CreateVaultWithTotp();
        var configPath = Path.Combine(_home, "config.json");
        File.WriteAllText(configPath, "{ esto no es json");

        var (exit, output) = Run("list", Master, CurrentCode(secret));
        Assert.Equal(2, exit);
        Assert.Contains("está dañado", output);
        Assert.Contains(configPath, output);
        Assert.DoesNotContain("Error inesperado", output);

        // Con la copia anterior sana al lado, la usa y abre normal.
        File.WriteAllText(configPath + ".bak", "{}");
        var (again, againOut) = Run("list", Master, CurrentCode(secret));
        Assert.Equal(0, again);
        Assert.Contains("Usé la copia anterior", againOut);
        Assert.Contains("correo", againOut);
    }

    private static int CountOf(string text, string part) => text.Split(part).Length - 1;

    [Fact]
    public void Zero_in_a_list_goes_back_to_the_menu()
    {
        var secret = CreateVaultWithTotp();

        // 9 respaldo -> "0. Volver" -> menú -> 0 salir. Sin "Presiona Enter" en medio.
        var (exit, output) = Run("", Master, CurrentCode(secret), "9", "0", "0");

        Assert.Equal(0, exit);
        Assert.Contains("0. Volver", output);
        Assert.Equal(2, CountOf(output, "Elige una opción"));
        Assert.DoesNotContain("Número no válido", output);
        Assert.DoesNotContain("Respaldo listo", output);
    }

    [Fact]
    public void Enter_alone_in_a_list_also_goes_back()
    {
        var secret = CreateVaultWithTotp();

        var (exit, output) = Run("", Master, CurrentCode(secret), "M", "", "0");

        Assert.Equal(0, exit);
        Assert.Equal(2, CountOf(output, "Elige una opción"));
        Assert.True(File.Exists(VaultPath)); // no movió nada
    }

    [Fact]
    public void Going_back_while_adding_saves_nothing()
    {
        var secret = CreateVaultWithTotp();

        // 2 guardar -> nombre, grupo, usuario, correo -> "¿La clave?" 0 = volver -> menú -> 0 salir
        var (exit, output) = Run("", Master, CurrentCode(secret), "2", "nueva", "", "", "", "0", "0");

        Assert.Equal(0, exit);
        Assert.Contains("0. Volver sin guardar", output);
        Assert.DoesNotContain("Guardado: nueva", output);
        using var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []);
        Assert.Null(s.Data.Find("nueva"));
    }

    [Fact]
    public void Enter_at_new_master_password_cancels_the_change()
    {
        var secret = CreateVaultWithTotp();

        // 5 cambiar clave maestra -> s -> Enter sin escribir = volver -> menú -> 0 salir
        var (exit, output) = Run("", Master, CurrentCode(secret), "5", "s", "", "0");

        Assert.Equal(0, exit);
        Assert.DoesNotContain("Clave maestra cambiada", output);
        using var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []); // la de antes sigue sirviendo
        Assert.NotNull(s.Data.Find("correo"));
    }

    [Fact]
    public void Changing_master_password_warns_that_old_backups_still_open()
    {
        CreateVaultWithoutTotp();
        const string NewMaster = "Nueva#Clave-123";

        // 5 cambiar clave -> s -> nueva x2 -> n (respaldo después) -> pausa -> 0 salir
        var (exit, output) = Run("", Master, "5", "s", NewMaster, NewMaster, "n", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("siguen abriendo con la", output);
        Assert.Contains("No hice el respaldo", output);
        using var s = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(NewMaster), () => []);
        Assert.NotNull(s.Data.Find("correo"));
    }

    [Fact]
    public void Folder_in_OneDrive_asks_before_using_it()
    {
        var cloud = Path.Combine(_home, "nube");
        var inCloud = Path.Combine(cloud, "Claves");

        // primera vez: s -> 2 (otra carpeta) -> una dentro de OneDrive -> n (no usarla) -> Enter = salir -> pausa
        var (exit, output) = RunWithEnv(new() { ["OneDrive"] = cloud }, "", "s", "2", inCloud, "n", "", "");

        Assert.Equal(0, exit);
        Assert.Contains("se sincroniza con OneDrive", output);
        Assert.Contains("No se creó la bóveda", output);
        Assert.False(Directory.Exists(inCloud));
    }

    [Fact]
    public void Menu_warns_when_the_vault_is_in_OneDrive()
    {
        CreateVaultWithoutTotp();

        var (exit, output) = RunWithEnv(new() { ["OneDrive"] = _home }, "", Master, "0");

        Assert.Equal(0, exit);
        Assert.Contains("Tu bóveda está en una carpeta que se sube a OneDrive", output);
    }

    // ---------- archivo llave nuevo (L) ----------

    private string GuidedDir => Path.Combine(_home, "UrbiKey");
    private string GuidedVault => Path.Combine(GuidedDir, "urbi.keys");
    private string GuidedKeyfile => Path.Combine(GuidedDir, "urbi.keyfile");

    /// <summary>Primera vez guiada, con el archivo llave junto a la bóveda (_home\UrbiKey).</summary>
    private void CreateGuidedVaultWithKeyfile()
    {
        var sameFolderOption = (UsbCount() + 1).ToString();
        Assert.Equal(0, Run("", "s", "1", sameFolderOption, Master, Master, "", "0").Exit);
        Assert.True(File.Exists(GuidedKeyfile));
    }

    [Fact]
    public void New_keyfile_makes_the_old_one_useless()
    {
        CreateGuidedVaultWithKeyfile();
        var oldBytes = File.ReadAllBytes(GuidedKeyfile);
        var usb2 = Path.Combine(_home, "usb2");

        // L -> otra carpeta -> usb2 -> clave maestra -> n (respaldo después) -> pausa -> 0 salir
        var (exit, output) = Run("", Master, "L", OtherFolderOption(), usb2, Master, "n", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Archivo llave nuevo listo", output);
        Assert.Contains("siguen abriendo con la llave VIEJA", output);
        var newKeyfile = Path.Combine(usb2, "UrbiKey", "urbi.keyfile");
        using (VaultSession.Open(GuidedVault, Encoding.UTF8.GetBytes(Master), () => File.ReadAllBytes(newKeyfile)))
        {
            // abre con la nueva
        }
        Assert.Throws<WrongCredentialsException>(() =>
            VaultSession.Open(GuidedVault, Encoding.UTF8.GetBytes(Master), () => oldBytes).Dispose());
        Assert.Contains(newKeyfile, Run("where").Out); // la configuración ya apunta a la nueva
    }

    [Fact]
    public void New_keyfile_in_the_same_place_replaces_the_old_file()
    {
        CreateGuidedVaultWithKeyfile();
        var oldBytes = File.ReadAllBytes(GuidedKeyfile);

        var (exit, output) = Run("", Master, "L", OtherFolderOption(), GuidedDir, Master, "n", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Archivo llave nuevo listo", output);
        Assert.False(File.ReadAllBytes(GuidedKeyfile).SequenceEqual(oldBytes));
        Assert.False(File.Exists(GuidedKeyfile + ".nuevo"));
        using (VaultSession.Open(GuidedVault, Encoding.UTF8.GetBytes(Master), () => File.ReadAllBytes(GuidedKeyfile)))
        {
            // abre con el archivo que quedó en la misma ruta
        }
    }

    [Fact]
    public void New_keyfile_with_wrong_master_password_changes_nothing()
    {
        CreateGuidedVaultWithKeyfile();
        var usb2 = Path.Combine(_home, "usb2");

        var (exit, output) = Run("", Master, "L", OtherFolderOption(), usb2, "otra-clave-cualquiera", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Esa no es tu clave maestra", output);
        Assert.False(File.Exists(Path.Combine(usb2, "UrbiKey", "urbi.keyfile")));
        using (VaultSession.Open(GuidedVault, Encoding.UTF8.GetBytes(Master), () => File.ReadAllBytes(GuidedKeyfile)))
        {
            // la llave de siempre sigue abriendo
        }
    }

    [Fact]
    public void Missing_keyfile_can_be_replaced_by_a_backup_for_one_run()
    {
        CreateGuidedVaultWithKeyfile();
        var backup = Path.Combine(_home, "respaldo", "urbi.keyfile");
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.Move(GuidedKeyfile, backup);

        // falta la llave -> ruta del respaldo -> pausa -> clave maestra -> 0 salir
        var (exit, output) = Run("", backup, "", Master, "0");

        Assert.Equal(0, exit);
        Assert.Contains("Uso ese archivo llave solo esta vez", output);
        Assert.Contains("Bóveda abierta", output);
        Assert.Contains(GuidedKeyfile, Run("where").Out); // la configuración no cambió
    }

    [Fact]
    public void First_time_can_be_left_with_zero()
    {
        var (exit, output) = Run("", "s", "0");

        Assert.Equal(0, exit);
        Assert.Contains("0. Salir", output);
        Assert.Contains("No se creó la bóveda", output);
        Assert.False(File.Exists(Path.Combine(_home, "UrbiKey", "urbi.keys")));
        Assert.False(File.Exists(Path.Combine(_home, "config.json")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }

    // ---------- importar desde CSV (8) ----------

    private const string TemplateCsv =
        "nombre;grupo;usuario;correo;clave;web;notas\r\n" +
        "banco;Bancos;maria;maria@correo.com;B4nco#Clave;banco.test;cuenta de ahorros\r\n" +
        "vpn;Trabajo;mlopez;;V#pn 2026;;\r\n";

    private string WriteCsv(string content, string name = "mis claves.csv")
    {
        Directory.CreateDirectory(_home); // en la primera vez todavía no existe
        var path = Path.Combine(_home, name);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }

    private VaultSession OpenGuided() =>
        VaultSession.Open(GuidedVault, Encoding.UTF8.GetBytes(Master), () => File.ReadAllBytes(GuidedKeyfile));

    [Fact]
    public void Template_csv_is_imported_then_wiped_and_deleted()
    {
        CreateGuidedVaultWithKeyfile();
        var csv = WriteCsv(TemplateCsv);

        // 8 -> 1 (ya tengo el archivo) -> ruta -> BORRAR -> pausa -> 0 salir
        var (exit, output) = Run("", Master, "8", "1", $"\"{csv}\"", "BORRAR", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("se BORRA POR COMPLETO", output);
        Assert.Contains("Importadas: 2.", output);
        Assert.Contains("se sobrescribió y se borró", output);
        Assert.DoesNotContain("B4nco#Clave", output);
        Assert.False(File.Exists(csv));
        using var s = OpenGuided();
        var banco = s.Data.Find("banco")!;
        Assert.Equal("Bancos", banco.Category);
        Assert.Equal("maria@correo.com", banco.Email);
        Assert.Equal("https://banco.test/", banco.Url);
        Assert.Equal("V#pn 2026", s.Data.Find("vpn")!.Secret);
    }

    [Fact]
    public void Csv_with_problems_imports_nothing_and_keeps_the_file()
    {
        CreateGuidedVaultWithKeyfile();
        var csv = WriteCsv("nombre;correo;clave\r\nbanco;maria@@x;Secreta#1\r\nvpn;;\r\nwifi;;Secreta#3\r\n");
        var before = File.ReadAllBytes(csv);

        var (exit, output) = Run("", Master, "8", "1", $"\"{csv}\"", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("No importé nada ni borré el archivo", output);
        Assert.Contains("Fila 2 (banco): el correo", output);
        Assert.Contains("Fila 3 (vpn): falta la clave.", output);
        Assert.DoesNotContain("Secreta#", output);
        Assert.Equal(before, File.ReadAllBytes(csv));
        using var s = OpenGuided();
        Assert.Empty(s.Data.Entries); // tampoco entró "wifi", que estaba bien
    }

    [Fact]
    public void Not_typing_BORRAR_imports_nothing_and_keeps_the_file()
    {
        CreateGuidedVaultWithKeyfile();
        var csv = WriteCsv(TemplateCsv);
        var before = File.ReadAllBytes(csv);

        var (exit, output) = Run("", Master, "8", "1", $"\"{csv}\"", "s", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("No importé nada y no toqué el archivo.", output);
        Assert.Equal(before, File.ReadAllBytes(csv));
        using var s = OpenGuided();
        Assert.Empty(s.Data.Entries);
    }

    [Fact]
    public void Csv_open_in_another_program_is_not_imported()
    {
        CreateGuidedVaultWithKeyfile();
        var csv = WriteCsv(TemplateCsv);

        string output;
        using (new FileStream(csv, FileMode.Open, FileAccess.Read, FileShare.Read)) // como Excel con el archivo abierto
        {
            (_, output) = Run("", Master, "8", "1", $"\"{csv}\"", "", "0");
        }

        Assert.Contains("abierto en otro programa", output);
        Assert.True(File.Exists(csv));
        using var s = OpenGuided();
        Assert.Empty(s.Data.Entries);
    }

    [Fact]
    public void Template_name_that_exists_with_other_data_is_a_problem()
    {
        CreateGuidedVaultWithKeyfile();
        Assert.Equal(0, Run("", Master, "8", "1", $"\"{WriteCsv(TemplateCsv)}\"", "BORRAR", "", "0").Exit);
        var again = WriteCsv("nombre;clave\r\nbanco;Otra#Clave\r\nvpn;V#pn 2026\r\n", "otra vez.csv");

        var (_, output) = Run("", Master, "8", "1", $"\"{again}\"", "", "0");

        Assert.Contains("Fila 2 (banco): ya tienes una credencial con ese nombre y otros datos.", output);
        Assert.True(File.Exists(again));
        using var s = OpenGuided();
        Assert.Equal("B4nco#Clave", s.Data.Find("banco")!.Secret);
    }

    [Fact]
    public void Template_is_created_next_to_the_vault_and_never_overwritten()
    {
        CreateGuidedVaultWithKeyfile();
        var template = Path.Combine(GuidedDir, "plantilla_urbikey.csv");

        var (exit, output) = Run("", Master, "8", "2", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Plantilla creada", output);
        var bytes = File.ReadAllBytes(template);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]); // UTF-8 con BOM: Excel lee bien las tildes
        Assert.Matches("^nombre[;,]grupo[;,]usuario[;,]correo[;,]clave[;,]web[;,]notas\r\n$", Encoding.UTF8.GetString(bytes[3..]));

        File.AppendAllText(template, "banco;B4nco#Clave\r\n");
        var (_, again) = Run("", Master, "8", "2", "", "0");
        Assert.Contains("Ya hay una plantilla", again);
        Assert.Contains("B4nco#Clave", File.ReadAllText(template));
    }

    [Fact]
    public void First_time_offers_to_import_a_csv()
    {
        var csv = WriteCsv(TemplateCsv);
        var sameFolderOption = (UsbCount() + 1).ToString();

        // primera vez guiada -> C (cargar desde CSV) -> 1 -> ruta -> BORRAR -> pausa -> 0 salir
        var (exit, output) = Run("", "s", "1", sameFolderOption, Master, Master, "c", "1", $"\"{csv}\"", "BORRAR", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Puedes cargarlas", output);
        Assert.Contains("Importadas: 2.", output);
        Assert.False(File.Exists(csv));
        using var s = OpenGuided();
        Assert.Equal(2, s.Data.Entries.Count);
    }
}
