using System.Runtime.Versioning;

namespace UrbiKey.Cli;

/// <summary>
/// Colores de la ventana. Claro = fondo blanco y letra negra (por defecto). Oscuro = fondo negro.
/// Al salir deja los colores como estaban.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Theme
{
    private static ConsoleColor _originalFg;
    private static ConsoleColor _originalBg;
    private static bool _saved;

    public static bool Light { get; private set; } = true;

    /// <summary>Código ANSI que vuelve a los colores del tema (lo usa el logo).</summary>
    public static string AnsiReset => Light ? "\u001b[0;30;107m" : "\u001b[0;37;40m";

    public static void Apply(bool light)
    {
        Light = light;
        if (Console.IsOutputRedirected)
        {
            return;
        }
        if (!_saved)
        {
            _originalFg = Console.ForegroundColor;
            _originalBg = Console.BackgroundColor;
            _saved = true;
        }
        Console.BackgroundColor = light ? ConsoleColor.White : ConsoleColor.Black;
        Console.ForegroundColor = light ? ConsoleColor.Black : ConsoleColor.Gray;
        Console.Clear();
    }

    public static void Restore()
    {
        if (!_saved || Console.IsOutputRedirected)
        {
            return;
        }
        Console.ForegroundColor = _originalFg;
        Console.BackgroundColor = _originalBg;
    }
}
