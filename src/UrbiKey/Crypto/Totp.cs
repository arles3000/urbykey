using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace UrbiKey.Crypto;

/// <summary>
/// Código de 6 dígitos cada 30 s (RFC 6238), compatible con Google y Microsoft Authenticator.
/// Es un control extra al abrir el programa: no entra en la llave de cifrado.
/// </summary>
public static class Totp
{
    public const int Digits = 6;
    public const int StepSeconds = 30;
    public const int SecretBytes = 20;

    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(SecretBytes);

    public static string Compute(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(secret, counter, hash);

        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
                     | (hash[offset + 1] << 16)
                     | (hash[offset + 2] << 8)
                     | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    /// <summary>Acepta el código actual y uno antes o después (reloj un poco corrido).</summary>
    public static bool Verify(byte[] secret, string code, DateTimeOffset now, int window = 1)
    {
        var clean = code.Replace(" ", "").Trim();
        if (clean.Length != Digits || !clean.All(char.IsAsciiDigit))
        {
            return false;
        }

        var given = Encoding.ASCII.GetBytes(clean);
        var step = now.ToUnixTimeSeconds() / StepSeconds;
        var match = false;
        for (var i = -window; i <= window; i++)
        {
            var expected = Encoding.ASCII.GetBytes(Compute(secret, step + i));
            match |= CryptographicOperations.FixedTimeEquals(expected, given);
        }
        return match;
    }

    public static string BuildUri(string base32Secret, string account) =>
        $"otpauth://totp/UrbiKey:{Uri.EscapeDataString(account)}?secret={base32Secret}&issuer=UrbiKey&digits={Digits}&period={StepSeconds}";
}
