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
    public static bool Verify(byte[] secret, string code, DateTimeOffset now, int window = 1) =>
        Match(secret, code, now, window) is not null;

    /// <summary>Como <see cref="Verify"/>, pero devuelve el paso de 30 s que coincidió (o null), para no aceptarlo dos veces.</summary>
    public static long? Match(byte[] secret, string code, DateTimeOffset now, int window = 1)
    {
        var clean = code.Replace(" ", "").Trim();
        if (clean.Length != Digits || !clean.All(char.IsAsciiDigit))
        {
            return null;
        }

        var given = Encoding.ASCII.GetBytes(clean);
        var step = now.ToUnixTimeSeconds() / StepSeconds;
        long? matched = null;
        for (var i = -window; i <= window; i++)
        {
            var expected = Encoding.ASCII.GetBytes(Compute(secret, step + i));
            // Se revisan todos los pasos siempre (mismo tiempo acierte o no).
            if (CryptographicOperations.FixedTimeEquals(expected, given) && matched is null)
            {
                matched = step + i;
            }
        }
        return matched;
    }

    /// <summary>
    /// Cada código sirve una sola vez: un paso igual o anterior al último usado ya no vale.
    /// Si el último usado quedó en el futuro (la hora del PC se atrasó), no se tiene en cuenta,
    /// para no bloquear la entrada hasta que el reloj lo alcance.
    /// </summary>
    public static bool AlreadyUsed(long step, long? lastUsedStep, DateTimeOffset now, int window = 1)
    {
        if (lastUsedStep is not { } last)
        {
            return false;
        }
        var current = now.ToUnixTimeSeconds() / StepSeconds;
        return step <= last && last <= current + window;
    }

    public static string BuildUri(string base32Secret, string account) =>
        $"otpauth://totp/UrbiKey:{Uri.EscapeDataString(account)}?secret={base32Secret}&issuer=UrbiKey&digits={Digits}&period={StepSeconds}";
}
