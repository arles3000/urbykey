using System.Security.Cryptography;
using System.Text;
using UrbiKey.Crypto;

namespace UrbiKey.Tests;

public class CryptoTests
{
    private static readonly KdfParams Fast = new(KdfParams.MinMemoryKiB, 1, 1);

    private static byte[] Pwd(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Encrypt_then_decrypt_returns_same_data()
    {
        var salt = VaultCrypto.NewSalt();
        var key = KeyDerivation.DeriveKey(Pwd("clave-larga-123"), null, salt, Fast);
        var data = Encoding.UTF8.GetBytes("{\"hola\":\"mundo\"}");

        var file = VaultCrypto.Encrypt(data, key, salt, Fast, usesKeyfile: false);

        Assert.Equal(data, VaultCrypto.Decrypt(file, key));
    }

    [Fact]
    public void Each_save_uses_a_new_nonce()
    {
        var salt = VaultCrypto.NewSalt();
        var key = KeyDerivation.DeriveKey(Pwd("clave-larga-123"), null, salt, Fast);

        var a = VaultCrypto.ReadHeader(VaultCrypto.Encrypt("x"u8, key, salt, Fast, false)).Nonce;
        var b = VaultCrypto.ReadHeader(VaultCrypto.Encrypt("x"u8, key, salt, Fast, false)).Nonce;

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Wrong_password_does_not_open()
    {
        var salt = VaultCrypto.NewSalt();
        var good = KeyDerivation.DeriveKey(Pwd("clave-buena-123"), null, salt, Fast);
        var bad = KeyDerivation.DeriveKey(Pwd("clave-mala-1234"), null, salt, Fast);
        var file = VaultCrypto.Encrypt("secreto"u8, good, salt, Fast, false);

        Assert.ThrowsAny<CryptographicException>(() => VaultCrypto.Decrypt(file, bad));
    }

    [Fact]
    public void Keyfile_changes_the_key()
    {
        var salt = VaultCrypto.NewSalt();
        var pwd = Pwd("clave-larga-123");

        var withoutKeyfile = KeyDerivation.DeriveKey(pwd, null, salt, Fast);
        var withKeyfile = KeyDerivation.DeriveKey(pwd, KeyDerivation.NewKeyfile(), salt, Fast);
        var otherKeyfile = KeyDerivation.DeriveKey(pwd, KeyDerivation.NewKeyfile(), salt, Fast);

        Assert.NotEqual(withoutKeyfile, withKeyfile);
        Assert.NotEqual(withKeyfile, otherKeyfile);
    }

    [Theory]
    [InlineData(5)]   // flags en la cabecera
    [InlineData(20)]  // salt
    [InlineData(50)]  // datos cifrados
    public void Changing_any_byte_is_detected(int position)
    {
        var salt = VaultCrypto.NewSalt();
        var key = KeyDerivation.DeriveKey(Pwd("clave-larga-123"), null, salt, Fast);
        var file = VaultCrypto.Encrypt(new byte[64], key, salt, Fast, false);

        file[position] ^= 0x01;

        Assert.ThrowsAny<Exception>(() => VaultCrypto.Decrypt(file, key));
    }

    [Fact]
    public void Header_keeps_kdf_params_and_keyfile_flag()
    {
        var salt = VaultCrypto.NewSalt();
        var key = KeyDerivation.DeriveKey(Pwd("clave-larga-123"), null, salt, Fast);
        var file = VaultCrypto.Encrypt("x"u8, key, salt, Fast, usesKeyfile: true);

        var header = VaultCrypto.ReadHeader(file);

        Assert.Equal(Fast, header.Kdf);
        Assert.True(header.UsesKeyfile);
        Assert.Equal(salt, header.Salt);
    }

    [Fact]
    public void Non_vault_file_is_rejected()
    {
        Assert.Throws<UrbiException>(() => VaultCrypto.ReadHeader(new byte[100]));
    }

    [Fact]
    public void Huge_kdf_memory_in_header_is_rejected()
    {
        Assert.Throws<UrbiException>(() => new KdfParams(KdfParams.MaxMemoryKiB + 1, 1, 1).Validate());
    }
}
