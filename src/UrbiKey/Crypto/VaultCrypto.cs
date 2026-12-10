using System.Buffers.Binary;
using System.Security.Cryptography;

namespace UrbiKey.Crypto;

public sealed record VaultHeader(KdfParams Kdf, bool UsesKeyfile, byte[] Salt, byte[] Nonce);

/// <summary>
/// Formato de urbi.keys (versión 1):
/// <code>
/// "URBK"(4) | versión(1) | flags(1) | memoriaKiB(4) | pasadas(4) | hilos(1) | salt(16) | nonce(12) | datos cifrados(n) | tag(16)
/// </code>
/// La cabecera (43 bytes) va como dato asociado de AES-GCM: si alguien la cambia, no abre.
/// </summary>
public static class VaultCrypto
{
    private static ReadOnlySpan<byte> Magic => "URBK"u8;
    public const byte FormatVersion = 1;
    private const byte FlagKeyfile = 0b0000_0001;

    public const int SaltSize = 16;
    public const int NonceSize = 12;
    public const int TagSize = 16;
    public const int HeaderSize = 4 + 1 + 1 + 4 + 4 + 1 + SaltSize + NonceSize;

    public static byte[] NewSalt() => RandomNumberGenerator.GetBytes(SaltSize);

    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, byte[] key, byte[] salt, KdfParams kdf, bool usesKeyfile)
    {
        // Nonce nuevo en cada guardado: nunca se repite con la misma llave.
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var output = new byte[HeaderSize + plaintext.Length + TagSize];
        var header = output.AsSpan(0, HeaderSize);
        WriteHeader(header, new VaultHeader(kdf, usesKeyfile, salt, nonce));

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(
            nonce,
            plaintext,
            output.AsSpan(HeaderSize, plaintext.Length),
            output.AsSpan(HeaderSize + plaintext.Length, TagSize),
            header);
        return output;
    }

    /// <exception cref="AuthenticationTagMismatchException">Llave mala o archivo cambiado.</exception>
    public static byte[] Decrypt(ReadOnlySpan<byte> file, byte[] key)
    {
        var header = ReadHeader(file);
        var cipherLength = file.Length - HeaderSize - TagSize;
        var plaintext = new byte[cipherLength];

        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(
            header.Nonce,
            file.Slice(HeaderSize, cipherLength),
            file.Slice(HeaderSize + cipherLength, TagSize),
            plaintext,
            file[..HeaderSize]);
        return plaintext;
    }

    public static VaultHeader ReadHeader(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderSize + TagSize || !file[..4].SequenceEqual(Magic))
        {
            throw new UrbiException("El archivo no es una bóveda de UrbiKey.");
        }
        if (file[4] != FormatVersion)
        {
            throw new UrbiException($"Versión de archivo no soportada: {file[4]}.");
        }

        var flags = file[5];
        var kdf = new KdfParams(
            BinaryPrimitives.ReadInt32LittleEndian(file.Slice(6, 4)),
            BinaryPrimitives.ReadInt32LittleEndian(file.Slice(10, 4)),
            file[14]);
        kdf.Validate();

        var salt = file.Slice(15, SaltSize).ToArray();
        var nonce = file.Slice(15 + SaltSize, NonceSize).ToArray();
        return new VaultHeader(kdf, (flags & FlagKeyfile) != 0, salt, nonce);
    }

    private static void WriteHeader(Span<byte> dest, VaultHeader h)
    {
        Magic.CopyTo(dest);
        dest[4] = FormatVersion;
        dest[5] = h.UsesKeyfile ? FlagKeyfile : (byte)0;
        BinaryPrimitives.WriteInt32LittleEndian(dest.Slice(6, 4), h.Kdf.MemoryKiB);
        BinaryPrimitives.WriteInt32LittleEndian(dest.Slice(10, 4), h.Kdf.Iterations);
        dest[14] = (byte)h.Kdf.Parallelism;
        h.Salt.CopyTo(dest.Slice(15, SaltSize));
        h.Nonce.CopyTo(dest.Slice(15 + SaltSize, NonceSize));
    }
}
