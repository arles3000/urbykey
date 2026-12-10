using System.Security.Cryptography;
using System.Text;

namespace UrbiKey.Crypto;

/// <summary>
/// Códigos de rescate: entran si pierdes el celular. Cada uno sirve una sola vez.
/// Formato XXXX-XXXX (40 bits al azar). Solo se guarda su SHA-256, dentro de la bóveda cifrada.
/// </summary>
public static class RecoveryCodes
{
    public const int Count = 8;
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // sin 0/O ni 1/I

    public static List<string> Generate()
    {
        var codes = new List<string>(Count);
        for (var i = 0; i < Count; i++)
        {
            var chars = new char[8];
            for (var j = 0; j < chars.Length; j++)
            {
                chars[j] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
            }
            codes.Add($"{new string(chars, 0, 4)}-{new string(chars, 4, 4)}");
        }
        return codes;
    }

    public static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(Normalize(code))));

    /// <summary>Quita espacios y guiones, y pasa a mayúsculas: "abcd efgh" = "ABCD-EFGH".</summary>
    public static string Normalize(string code) =>
        new([.. code.ToUpperInvariant().Where(c => c is not (' ' or '-'))]);

    public static bool LooksLikeCode(string input) => Normalize(input).Length == 8;

    /// <summary>Si el código es válido, lo quita de la lista (un solo uso) y devuelve true.</summary>
    public static bool TryUse(List<string> hashes, string input)
    {
        if (!LooksLikeCode(input))
        {
            return false;
        }
        var given = Encoding.ASCII.GetBytes(Hash(input));
        for (var i = 0; i < hashes.Count; i++)
        {
            if (CryptographicOperations.FixedTimeEquals(given, Encoding.ASCII.GetBytes(hashes[i])))
            {
                hashes.RemoveAt(i);
                return true;
            }
        }
        return false;
    }
}
