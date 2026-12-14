using System.Security.Cryptography;
using System.Text.Json;
using UrbiKey.Crypto;

namespace UrbiKey.Vault;

/// <summary>Bóveda abierta en memoria. Al cerrar (Dispose) borra la llave.</summary>
public sealed class VaultSession : IDisposable
{
    private string _path;

    public string Path => _path;
    private byte[] _key;
    private byte[] _salt;
    private KdfParams _kdf;

    public VaultData Data { get; }
    public bool UsesKeyfile { get; private set; }

    private VaultSession(string path, byte[] key, byte[] salt, KdfParams kdf, bool usesKeyfile, VaultData data)
    {
        _path = path;
        _key = key;
        _salt = salt;
        _kdf = kdf;
        UsesKeyfile = usesKeyfile;
        Data = data;
    }

    public static VaultSession Create(string path, byte[] password, byte[]? keyfile, KdfParams kdf)
    {
        if (File.Exists(path))
        {
            throw new UrbiException($"Ya existe una bóveda en {path}. No la sobrescribo.");
        }
        var salt = VaultCrypto.NewSalt();
        var key = KeyDerivation.DeriveKey(password, keyfile, salt, kdf);
        var session = new VaultSession(path, key, salt, kdf, keyfile is not null, new VaultData());
        session.Save();
        return session;
    }

    public static bool RequiresKeyfile(string path) =>
        VaultCrypto.ReadHeader(File.ReadAllBytes(path)).UsesKeyfile;

    public static VaultSession Open(string path, byte[] password, Func<byte[]> loadKeyfile)
    {
        var file = File.ReadAllBytes(path);
        var header = VaultCrypto.ReadHeader(file);
        var keyfile = header.UsesKeyfile ? loadKeyfile() : null;

        byte[] key;
        try
        {
            key = KeyDerivation.DeriveKey(password, keyfile, header.Salt, header.Kdf);
        }
        finally
        {
            if (keyfile is not null)
            {
                CryptographicOperations.ZeroMemory(keyfile);
            }
        }

        byte[] plaintext;
        try
        {
            plaintext = VaultCrypto.Decrypt(file, key);
        }
        catch (AuthenticationTagMismatchException)
        {
            CryptographicOperations.ZeroMemory(key);
            throw new WrongCredentialsException("No abre: clave maestra o archivo llave incorrectos, o el archivo fue modificado.");
        }

        VaultData? data;
        try
        {
            data = JsonSerializer.Deserialize(plaintext, VaultJsonContext.Default.VaultData);
        }
        catch (JsonException)
        {
            data = null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        if (data is null)
        {
            CryptographicOperations.ZeroMemory(key); // no dejar la llave en memoria si no se va a usar
            throw new UrbiException(
                $"La bóveda abrió, pero su contenido está dañado. Usa la copia anterior ({System.IO.Path.GetFileName(AtomicFile.BackupPath(path))}) o un respaldo.");
        }
        return new VaultSession(path, key, header.Salt, header.Kdf, header.UsesKeyfile, data);
    }

    public void Save()
    {
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(Data, VaultJsonContext.Default.VaultData);
        try
        {
            var encrypted = VaultCrypto.Encrypt(plaintext, _key, _salt, _kdf, UsesKeyfile);
            AtomicFile.Write(_path, encrypted);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>
    /// Lee el archivo guardado con la llave de esta sesión y devuelve sus credenciales.
    /// Sirve para comprobar que un guardado quedó bien antes de borrar algo que dependa de él.
    /// </summary>
    public List<Entry> ReadSavedEntries()
    {
        byte[] plaintext;
        try
        {
            plaintext = VaultCrypto.Decrypt(File.ReadAllBytes(_path), _key);
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new UrbiException("La bóveda guardada no abre con la llave de esta sesión.");
        }
        try
        {
            return JsonSerializer.Deserialize(plaintext, VaultJsonContext.Default.VaultData)?.Entries
                   ?? throw new UrbiException("La bóveda guardada está vacía o dañada.");
        }
        catch (JsonException)
        {
            throw new UrbiException("La bóveda guardada está dañada.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>¿Esta clave maestra y este archivo llave dan la misma llave con la que está abierta la bóveda?</summary>
    public bool Matches(byte[] password, byte[]? keyfile)
    {
        var key = KeyDerivation.DeriveKey(password, keyfile, _salt, _kdf);
        try
        {
            return CryptographicOperations.FixedTimeEquals(key, _key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Nueva clave maestra (y nuevo salt). Borra la copia .bak vieja.</summary>
    public void ChangePassword(byte[] newPassword, byte[]? keyfile, KdfParams kdf)
    {
        var salt = VaultCrypto.NewSalt();
        var key = KeyDerivation.DeriveKey(newPassword, keyfile, salt, kdf);
        var (oldKey, oldSalt, oldKdf, oldUsesKeyfile) = (_key, _salt, _kdf, UsesKeyfile);
        (_key, _salt, _kdf, UsesKeyfile) = (key, salt, kdf, keyfile is not null);
        try
        {
            Save();
        }
        catch
        {
            // No se guardó: el archivo sigue con la llave vieja, así que la sesión también vuelve a ella.
            CryptographicOperations.ZeroMemory(key);
            (_key, _salt, _kdf, UsesKeyfile) = (oldKey, oldSalt, oldKdf, oldUsesKeyfile);
            throw;
        }
        CryptographicOperations.ZeroMemory(oldKey);
        AtomicFile.DeleteBackup(_path);
    }

    /// <summary>
    /// Guarda la bóveda en otra ruta, comprueba que se lee, y recién entonces borra la vieja y su .bak.
    /// </summary>
    public void MoveTo(string newPath)
    {
        var full = System.IO.Path.GetFullPath(newPath);
        if (string.Equals(full, System.IO.Path.GetFullPath(_path), StringComparison.OrdinalIgnoreCase))
        {
            throw new UrbiException("La bóveda ya está en esa carpeta.");
        }
        if (File.Exists(full))
        {
            throw new UrbiException($"Ya hay una bóveda en {full}. No la toco.");
        }

        var oldPath = _path;
        _path = full;
        try
        {
            Save();
            VaultCrypto.Decrypt(File.ReadAllBytes(full), _key); // prueba que la copia nueva abre
        }
        catch
        {
            _path = oldPath;
            if (File.Exists(full))
            {
                File.Delete(full);
            }
            throw;
        }

        File.Delete(oldPath);
        AtomicFile.DeleteBackup(oldPath);
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(_key);
}
