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

    public void Dispose()
    {
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }
}
