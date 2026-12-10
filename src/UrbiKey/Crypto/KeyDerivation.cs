using System.Security.Cryptography;
using Konscious.Security.Cryptography;

namespace UrbiKey.Crypto;

public static class KeyDerivation
{
    public const int KeySize = 32;
    public const int MinKeyfileBytes = 32;
    public const int MaxKeyfileBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Llave AES = Argon2id(clave maestra, salt, secreto = SHA-256(archivo llave)).
    /// Sin el archivo llave correcto la llave sale distinta y el archivo no abre.
    /// </summary>
    public static byte[] DeriveKey(byte[] password, byte[]? keyfile, byte[] salt, KdfParams p)
    {
        if (password.Length == 0)
        {
            throw new UrbiException("La clave maestra está vacía.");
        }
        p.Validate();
        byte[]? secret = keyfile is null ? null : SHA256.HashData(keyfile);
        try
        {
            using var argon = new Argon2id(password)
            {
                Salt = salt,
                MemorySize = p.MemoryKiB,
                Iterations = p.Iterations,
                DegreeOfParallelism = p.Parallelism,
            };
            if (secret is not null)
            {
                argon.KnownSecret = secret;
            }
            return argon.GetBytes(KeySize);
        }
        finally
        {
            if (secret is not null)
            {
                CryptographicOperations.ZeroMemory(secret);
            }
        }
    }

    public static byte[] NewKeyfile() => RandomNumberGenerator.GetBytes(64);

    public static byte[] LoadKeyfile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new UrbiException("Esta bóveda pide archivo llave. Usa --keyfile <ruta> o configúralo con 'urbikey init'.");
        }
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new UrbiException($"No encuentro el archivo llave: {path}. ¿Conectaste el USB?");
        }
        if (info.Length < MinKeyfileBytes || info.Length > MaxKeyfileBytes)
        {
            throw new UrbiException("El archivo llave tiene un tamaño no válido.");
        }
        return File.ReadAllBytes(path);
    }
}
