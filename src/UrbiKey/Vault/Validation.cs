using System.Text.RegularExpressions;

namespace UrbiKey.Vault;

/// <summary>Formatos de página web y correo. Devuelven el valor limpio, o null si no es válido.</summary>
public static partial class Validation
{
    /// <summary>
    /// Acepta "https://sitio.com/ruta" o "sitio.com" (le agrega https://).
    /// Solo http y https, y el sitio debe tener un punto (o ser localhost).
    /// </summary>
    public static string? NormalizeUrl(string input)
    {
        var text = input.Trim();
        if (text.Length == 0 || text.Any(char.IsWhiteSpace))
        {
            return null;
        }
        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || string.IsNullOrEmpty(uri.Host))
        {
            return null;
        }
        var host = uri.Host;
        var hostOk = host == "localhost"
                     || (host.Contains('.') && !host.StartsWith('.') && !host.EndsWith('.') && !host.Contains(".."));
        return hostOk ? uri.ToString() : null;
    }

    /// <summary>Formato nombre@dominio.ext, sin espacios ni puntos dobles.</summary>
    public static string? NormalizeEmail(string input)
    {
        var text = input.Trim();
        return EmailRegex().IsMatch(text) && !text.Contains("..", StringComparison.Ordinal) ? text : null;
    }

    [GeneratedRegex(@"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}$")]
    private static partial Regex EmailRegex();
}
