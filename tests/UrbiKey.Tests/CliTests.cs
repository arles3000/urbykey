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

    private (int Exit, string Out) Run(string args, params string[] input)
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
        s.Data.Entries.Add(new Entry { Name = "correo", User = "jorge", Secret = "MiSecreto#1" });
        s.Save();
        return secret;
    }

    private static string CurrentCode(byte[] secret) =>
        Totp.Compute(secret, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / Totp.StepSeconds);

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
        Assert.Equal(0, Run("add banco", Master, "yo", "Clave#Banco1", "Clave#Banco1", "", "").Exit);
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
        // Opciones del paso 1: [USBs conectados...], este PC, otra carpeta, sin archivo llave.
        var thisPcOption = DriveInfo.GetDrives().Count(d => d.DriveType == DriveType.Removable && d.IsReady) + 1;

        var (firstExit, firstOut) = Run("",
            "s", thisPcOption.ToString(), Master, Master, "",            // primera vez
            "5", "correo", "1", "jorge", "MiSecreto#1", "MiSecreto#1", "", "", "", // guardar
            "0");                                                          // salir

        Assert.Equal(0, firstExit);
        Assert.Contains("primera vez", firstOut);
        Assert.Contains("Guardado: correo", firstOut);
        Assert.True(File.Exists(Path.Combine(_home, "urbi.keyfile")));

        var (dailyExit, dailyOut) = Run("",
            "?", "",                 // ver la guía sin gastar intento
            Master,
            "4", "1", "",            // ver la clave 1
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

        // 4 = ver; "corr" = buscar; da una sola -> la muestra
        var (exit, output) = Run("", Master, CurrentCode(secret), "4", "corr", "", "0");

        Assert.Equal(0, exit);
        Assert.Contains("Encontré: correo", output);
        Assert.Contains("MiSecreto#1", output);

        using var opened = VaultSession.Open(VaultPath, Encoding.UTF8.GetBytes(Master), () => []);
        Assert.Equal(1, opened.Data.Find("correo")!.UseCount);
    }

    [Fact]
    public void Version_shows_in_banner_and_command()
    {
        var (_, output) = Run("version");
        Assert.Matches(@"UrbiKey v\d+\.\d+\.\d+", output);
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

    public void Dispose()
    {
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }
}
