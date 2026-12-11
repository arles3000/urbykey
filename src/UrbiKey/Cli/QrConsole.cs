using QRCoder;

namespace UrbiKey.Cli;

/// <summary>Dibuja un código QR en la consola con medios bloques (2 filas por línea).</summary>
public static class QrConsole
{
    // Negro sobre blanco puro: el celular lo lee mejor, sea cual sea el tema.
    private const string QrColors = "\u001b[0;38;2;0;0;0;48;2;255;255;255m";

    public static void Print(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var matrix = data.ModuleMatrix; // ya trae el margen blanco alrededor

        var ansi = !Console.IsOutputRedirected && OperatingSystem.IsWindows() && Theme.UsesAnsi;
        var classic = !Console.IsOutputRedirected && !ansi;
        var previousFg = classic ? Console.ForegroundColor : default;
        var previousBg = classic ? Console.BackgroundColor : default;
        try
        {
            for (var row = 0; row < matrix.Count; row += 2)
            {
                if (ansi)
                {
                    Console.Write(QrColors);
                }
                else if (classic)
                {
                    Console.ForegroundColor = ConsoleColor.Black;
                    Console.BackgroundColor = ConsoleColor.White;
                }
                for (var col = 0; col < matrix[row].Length; col++)
                {
                    var top = matrix[row][col];
                    var bottom = row + 1 < matrix.Count && matrix[row + 1][col];
                    Console.Write((top, bottom) switch
                    {
                        (true, true) => '█',
                        (true, false) => '▀',
                        (false, true) => '▄',
                        _ => ' ',
                    });
                }
                Restore(ansi, classic, previousFg, previousBg);
                Console.WriteLine();
            }
        }
        finally
        {
            Restore(ansi, classic, previousFg, previousBg);
        }
    }

    private static void Restore(bool ansi, bool classic, ConsoleColor fg, ConsoleColor bg)
    {
        if (ansi && OperatingSystem.IsWindows())
        {
            Console.Write(Theme.AnsiReset);
        }
        else if (classic)
        {
            Console.ForegroundColor = fg;
            Console.BackgroundColor = bg;
        }
    }
}
