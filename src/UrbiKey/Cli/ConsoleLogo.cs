using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace UrbiKey.Cli;

/// <summary>
/// Dibuja el logo (conejo) con medios bloques y color de 24 bits.
/// Si la consola no soporta colores, no dibuja nada.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class ConsoleLogo
{
    private static string Reset => Theme.AnsiReset;

    public static void Print()
    {
        if (Console.IsOutputRedirected || !EnableVirtualTerminal())
        {
            return;
        }
        var pixels = Load();
        if (pixels is null)
        {
            return;
        }

        var sb = new StringBuilder();
        var height = pixels.GetLength(0);
        var width = pixels.GetLength(1);
        for (var row = 0; row < height; row += 2)
        {
            sb.Append("  ");
            for (var col = 0; col < width; col++)
            {
                var top = pixels[row, col];
                var bottom = row + 1 < height ? pixels[row + 1, col] : null;
                sb.Append(Cell(top, bottom));
            }
            sb.Append(Reset).AppendLine();
        }
        Console.Write(sb.ToString());
    }

    /// <summary>Una celda = 2 píxeles: arriba con color de letra, abajo con color de fondo.</summary>
    private static string Cell(string? top, string? bottom) => (top, bottom) switch
    {
        (null, null) => Reset + " ",
        (not null, null) => $"{Reset}{Fg(top)}▀",
        (null, not null) => $"{Reset}{Fg(bottom)}▄",
        _ => $"{Fg(top)}{Bg(bottom!)}▀",
    };

    private static string Fg(string hex) => $"\u001b[38;2;{Rgb(hex)}m";
    private static string Bg(string hex) => $"\u001b[48;2;{Rgb(hex)}m";

    private static string Rgb(string hex)
    {
        int r = Convert.ToInt32(hex[..2], 16), g = Convert.ToInt32(hex[2..4], 16), b = Convert.ToInt32(hex[4..6], 16);
        if (Theme.Light && Math.Min(r, Math.Min(g, b)) > 215)
        {
            // Con fondo blanco, lo blanco del conejo (oreja, cara) se pierde: lo paso a gris azulado.
            (r, g, b) = (190, 208, 228);
        }
        return $"{r};{g};{b}";
    }

    private static string?[,]? Load()
    {
        using var stream = typeof(ConsoleLogo).Assembly.GetManifestResourceStream("UrbiKey.logo.txt");
        if (stream is null)
        {
            return null;
        }
        using var reader = new StreamReader(stream);
        var size = reader.ReadLine()?.Split(' ');
        if (size is not [var w, var h] || !int.TryParse(w, out var width) || !int.TryParse(h, out var height))
        {
            return null;
        }

        var pixels = new string?[height, width];
        for (var y = 0; y < height; y++)
        {
            var cells = reader.ReadLine()?.Split(' ') ?? [];
            for (var x = 0; x < width && x < cells.Length; x++)
            {
                pixels[y, x] = cells[x] is { Length: 6 } hex ? hex : null;
            }
        }
        return pixels;
    }

    // Activa los colores ANSI en la consola clásica de Windows (Windows Terminal ya los tiene).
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
