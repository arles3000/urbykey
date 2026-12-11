using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UrbiKey.Cli;

/// <summary>Un tema: nombre que se guarda, nombre que se muestra, fondo y letra (RRGGBB).</summary>
internal sealed record ThemeColors(string Id, string Label, string Background, string Text)
{
    public bool IsLight => Id != "oscuro";
}

/// <summary>
/// Colores de la ventana con color de 24 bits (secuencias ANSI). La tecla T pasa al siguiente tema.
/// Solo escribe texto en la consola: nunca mueve ni cambia el tamaño de la ventana.
/// Al salir deja los colores como estaban.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class Theme
{
    public static readonly IReadOnlyList<ThemeColors> All =
    [
        new("crema", "Crema", "F5F1E6", "2B2B2B"),
        new("azul", "Azul niebla", "E6EEF5", "1F2A36"),
        new("gris", "Gris perla", "E9ECEF", "2B2B2B"),
        new("verde", "Verde salvia", "E8F0E6", "26302A"),
        new("blanco", "Blanco", "F2F2F2", "000000"),
        new("oscuro", "Oscuro", "0C0C0C", "CCCCCC"),
    ];

    public const string DefaultId = "crema";

    private static ConsoleColor _originalFg;
    private static ConsoleColor _originalBg;
    private static bool _saved;
    private static bool _vt;

    public static ThemeColors Current { get; private set; } = All[0];

    /// <summary>True si la consola acepta colores de 24 bits (ANSI).</summary>
    public static bool UsesAnsi => _vt;

    public static bool Light => Current.IsLight;

    /// <summary>Vuelve a los colores del tema (lo usan el logo y el QR).</summary>
    public static string AnsiReset => $"\u001b[0;38;2;{Rgb(Current.Text)};48;2;{Rgb(Current.Background)}m";

    public static ThemeColors Find(string? id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public static ThemeColors Next(string? id)
    {
        var i = All.ToList().IndexOf(Find(id));
        return All[(i + 1) % All.Count];
    }

    public static void Apply(string? id)
    {
        Current = Find(id);
        if (Console.IsOutputRedirected)
        {
            return;
        }
        if (!_saved)
        {
            _originalFg = Console.ForegroundColor;
            _originalBg = Console.BackgroundColor;
            _saved = true;
            _vt = EnableVirtualTerminal();
        }

        if (_vt)
        {
            // OSC 10/11: letra y fondo "por defecto" de Windows Terminal, así al maximizar todo sale del mismo color.
            Console.Write($"\u001b]10;{OscRgb(Current.Text)}\u001b\\\u001b]11;{OscRgb(Current.Background)}\u001b\\");
            Console.Write(AnsiReset);
        }
        else
        {
            // Consola sin colores ANSI: lo más parecido con los 16 colores clásicos.
            Console.BackgroundColor = Current.IsLight ? ConsoleColor.White : ConsoleColor.Black;
            Console.ForegroundColor = Current.IsLight ? ConsoleColor.Black : ConsoleColor.Gray;
        }
        Clear();
    }

    /// <summary>Borra la pantalla pintándola con el fondo del tema.</summary>
    public static void Clear()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }
        if (_vt)
        {
            Console.Write($"{AnsiReset}\u001b[2J\u001b[3J\u001b[H");
        }
        else
        {
            Console.Clear();
        }
    }

    public static void Restore()
    {
        if (!_saved || Console.IsOutputRedirected)
        {
            return;
        }
        if (_vt)
        {
            Console.Write("\u001b[0m\u001b]110\u001b\\\u001b]111\u001b\\");
        }
        Console.ForegroundColor = _originalFg;
        Console.BackgroundColor = _originalBg;
    }

    private static string Rgb(string hex) =>
        $"{Convert.ToInt32(hex[..2], 16)};{Convert.ToInt32(hex[2..4], 16)};{Convert.ToInt32(hex[4..6], 16)}";

    private static string OscRgb(string hex) => $"rgb:{hex[..2]}/{hex[2..4]}/{hex[4..6]}".ToLowerInvariant();

    private const int StdOutputHandle = -11;
    private const uint EnableVirtualTerminalProcessing = 0x0004;

    private static bool EnableVirtualTerminal()
    {
        var handle = GetStdHandle(StdOutputHandle);
        if (handle == IntPtr.Zero || !GetConsoleMode(handle, out var mode))
        {
            return false;
        }
        return (mode & EnableVirtualTerminalProcessing) != 0
               || SetConsoleMode(handle, mode | EnableVirtualTerminalProcessing);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GetStdHandle(int nStdHandle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);
}
