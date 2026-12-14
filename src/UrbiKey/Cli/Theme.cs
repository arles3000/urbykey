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

    // Repetir el OSC 10/11 al arrancar: primero a los 300 ms y luego cada 600 ms, 8 veces (~4,5 s en total).
    private const int ResendFirstMs = 300;
    private const int ResendEveryMs = 600;
    private const int ResendTimes = 8;

    private static readonly Lock Gate = new();
    private static ConsoleColor _originalFg;
    private static ConsoleColor _originalBg;
    private static bool _saved;
    private static bool _vt;
    private static bool _active; // entre Apply y Restore: solo ahí se piden los colores a la terminal
    private static Timer? _resend;
    private static int _resendsLeft;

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
        lock (Gate)
        {
            Current = Find(id);
        }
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

        if (!_vt)
        {
            // Consola sin colores ANSI: lo más parecido con los 16 colores clásicos.
            Console.BackgroundColor = Current.IsLight ? ConsoleColor.White : ConsoleColor.Black;
            Console.ForegroundColor = Current.IsLight ? ConsoleColor.Black : ConsoleColor.Gray;
            Clear();
            return;
        }

        lock (Gate)
        {
            _active = true;
        }
        Clear(); // también pide los colores por defecto (OSC 10/11)
        ResendForAWhile();
    }

    /// <summary>Borra la pantalla pintándola con el fondo del tema.</summary>
    public static void Clear()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }
        if (!_vt)
        {
            Console.Clear();
            return;
        }
        lock (Gate)
        {
            // Cada pantalla nueva vuelve a pedir el fondo por defecto: si Windows Terminal volvió a los colores
            // de su perfil, el área nueva al maximizar y el borde quedan otra vez del color del tema.
            Console.Write($"{(_active ? DefaultColors : "")}{AnsiReset}\u001b[2J\u001b[3J\u001b[H");
        }
    }

    public static void Restore()
    {
        if (!_saved || Console.IsOutputRedirected)
        {
            return;
        }
        lock (Gate)
        {
            _active = false;
            _resend?.Dispose();
            _resend = null;
        }
        if (_vt)
        {
            Console.Write("\u001b[0m\u001b]110\u001b\\\u001b]111\u001b\\");
        }
        Console.ForegroundColor = _originalFg;
        Console.BackgroundColor = _originalBg;
    }

    /// <summary>OSC 10/11: letra y fondo "por defecto" de Windows Terminal (el área nueva al maximizar y el borde).</summary>
    private static string DefaultColors =>
        $"\u001b]10;{OscRgb(Current.Text)}\u001b\\\u001b]11;{OscRgb(Current.Background)}\u001b\\";

    /// <summary>
    /// Al abrir urbikey.exe directo (acceso directo o doble clic), Windows le pasa la consola a Windows Terminal,
    /// y este aplica los colores de su perfil un momento después. El exe AOT arranca antes de eso y Windows
    /// Terminal pisaba el fondo pedido: al maximizar, lo de abajo salía negro. Por eso el pedido se repite unos
    /// segundos. Solo escribe texto: no mueve ni cambia el tamaño de la ventana.
    /// </summary>
    private static void ResendForAWhile()
    {
        lock (Gate)
        {
            _resendsLeft = ResendTimes;
            _resend ??= new Timer(_ => Resend());
            _resend.Change(ResendFirstMs, ResendEveryMs);
        }
    }

    private static void Resend()
    {
        lock (Gate)
        {
            if (!_active || _resendsLeft <= 0)
            {
                _resend?.Change(Timeout.Infinite, Timeout.Infinite);
                return;
            }
            _resendsLeft--;
            try
            {
                Console.Write(DefaultColors);
            }
            catch (IOException)
            {
                _resendsLeft = 0; // la consola se cerró: no hay a quién pedirle colores
            }
        }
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
