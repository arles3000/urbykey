using System.Text;
using UrbiKey.Crypto;
using UrbiKey.Vault;

namespace UrbiKey.Tests;

public sealed class VaultSessionTests : IDisposable
{
    private static readonly KdfParams Fast = new(KdfParams.MinMemoryKiB, 1, 1);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "urbikey-tests-" + Guid.NewGuid().ToString("N"));
    private string VaultPath => Path.Combine(_dir, "urbi.keys");

    private static byte[] Pwd(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Saved_entries_survive_reopen()
    {
        var keyfile = KeyDerivation.NewKeyfile();
        using (var s = VaultSession.Create(VaultPath, Pwd("clave-larga-123"), (byte[])keyfile.Clone(), Fast))
        {
            s.Data.Entries.Add(new Entry { Name = "correo", User = "maria", Secret = "s3cr3t" });
            s.Save();
        }

        using var opened = VaultSession.Open(VaultPath, Pwd("clave-larga-123"), () => (byte[])keyfile.Clone());

        Assert.Equal("s3cr3t", opened.Data.Find("CORREO")?.Secret);
        Assert.True(opened.UsesKeyfile);
    }

    [Fact]
    public void File_on_disk_has_no_plain_text()
    {
        using (var s = VaultSession.Create(VaultPath, Pwd("clave-larga-123"), null, Fast))
        {
            s.Data.Entries.Add(new Entry { Name = "banco", Secret = "MiClaveDelBanco" });
            s.Save();
        }

        var raw = Encoding.UTF8.GetString(File.ReadAllBytes(VaultPath));
        Assert.DoesNotContain("MiClaveDelBanco", raw);
        Assert.DoesNotContain("banco", raw);
    }

    [Fact]
    public void Missing_or_wrong_keyfile_does_not_open()
    {
        var keyfile = KeyDerivation.NewKeyfile();
        VaultSession.Create(VaultPath, Pwd("clave-larga-123"), keyfile, Fast).Dispose();

        Assert.Throws<WrongCredentialsException>(() =>
            VaultSession.Open(VaultPath, Pwd("clave-larga-123"), KeyDerivation.NewKeyfile));
    }

    [Fact]
    public void Create_never_overwrites()
    {
        VaultSession.Create(VaultPath, Pwd("clave-larga-123"), null, Fast).Dispose();

        Assert.Throws<UrbiException>(() => VaultSession.Create(VaultPath, Pwd("otra-clave-123"), null, Fast));
    }

    [Fact]
    public void Change_password_works_and_removes_old_backup()
    {
        using (var s = VaultSession.Create(VaultPath, Pwd("clave-vieja-123"), null, Fast))
        {
            s.Data.Entries.Add(new Entry { Name = "a", Secret = "1" });
            s.Save(); // crea .bak
            s.ChangePassword(Pwd("clave-nueva-123"), null, Fast);
        }

        Assert.False(File.Exists(AtomicFile.BackupPath(VaultPath)));
        Assert.Throws<WrongCredentialsException>(() => VaultSession.Open(VaultPath, Pwd("clave-vieja-123"), () => []));
        using var opened = VaultSession.Open(VaultPath, Pwd("clave-nueva-123"), () => []);
        Assert.Equal("1", opened.Data.Find("a")?.Secret);
    }

    [Fact]
    public void Totp_secret_is_stored_encrypted()
    {
        var base32 = Base32.Encode(Totp.NewSecret());
        using (var s = VaultSession.Create(VaultPath, Pwd("clave-larga-123"), null, Fast))
        {
            s.Data.TotpSecret = base32;
            s.Save();
        }

        Assert.DoesNotContain(base32, Encoding.ASCII.GetString(File.ReadAllBytes(VaultPath)));
        using var opened = VaultSession.Open(VaultPath, Pwd("clave-larga-123"), () => []);
        Assert.Equal(base32, opened.Data.TotpSecret);
    }

    [Fact]
    public void Generated_passwords_have_every_kind_of_char()
    {
        var p = PasswordGenerator.Generate(24);
        Assert.Equal(24, p.Length);
        Assert.Contains(p, char.IsLower);
        Assert.Contains(p, char.IsUpper);
        Assert.Contains(p, char.IsDigit);
        Assert.Contains(p, c => !char.IsLetterOrDigit(c));
    }

    [Theory]
    [InlineData("esto no es json")]
    [InlineData("null")]
    public void Damaged_content_gives_clear_error(string content)
    {
        // Cifrado bien (abre con la clave correcta), pero lo de adentro no es una bóveda.
        var salt = VaultCrypto.NewSalt();
        var key = KeyDerivation.DeriveKey(Pwd("clave-larga-123"), null, salt, Fast);
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(VaultPath, VaultCrypto.Encrypt(Encoding.UTF8.GetBytes(content), key, salt, Fast, usesKeyfile: false));

        var ex = Assert.Throws<UrbiException>(() => VaultSession.Open(VaultPath, Pwd("clave-larga-123"), () => []));

        Assert.Contains("dañado", ex.Message);
        Assert.Contains("urbi.keys.bak", ex.Message);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
