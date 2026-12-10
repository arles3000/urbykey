using System.Security.Cryptography;

namespace UrbiKey.Crypto;

public static class PasswordGenerator
{
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%^&*-_=+?";
    private const string All = Lower + Upper + Digits + Symbols;

    public const int MinLength = 12;
    public const int MaxLength = 128;

    /// <summary>Clave al azar con al menos una minúscula, mayúscula, número y símbolo.</summary>
    public static string Generate(int length = 24)
    {
        if (length is < MinLength or > MaxLength)
        {
            throw new UrbiException($"El largo debe estar entre {MinLength} y {MaxLength}.");
        }

        var chars = new char[length];
        chars[0] = Pick(Lower);
        chars[1] = Pick(Upper);
        chars[2] = Pick(Digits);
        chars[3] = Pick(Symbols);
        for (var i = 4; i < length; i++)
        {
            chars[i] = Pick(All);
        }
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        var result = new string(chars);
        Array.Clear(chars);
        return result;
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
}
