using QRCoder;

namespace UrbiKey.Cli;

/// <summary>Dibuja un código QR en la consola con medios bloques (2 filas por línea).</summary>
public static class QrConsole
{
    public static void Print(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var matrix = data.ModuleMatrix; // ya trae el margen blanco alrededor

        var useColors = !Console.IsOutputRedirected;
        var previousFg = Console.ForegroundColor;
        var previousBg = Console.BackgroundColor;
        try
        {
            for (var row = 0; row < matrix.Count; row += 2)
            {
                if (useColors)
                {
                    Console.ForegroundColor = ConsoleColor.Black; // módulo oscuro
                    Console.BackgroundColor = ConsoleColor.White; // fondo claro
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
                if (useColors)
                {
                    Console.ForegroundColor = previousFg;
                    Console.BackgroundColor = previousBg;
                }
                Console.WriteLine();
            }
        }
        finally
        {
            if (useColors)
            {
                Console.ForegroundColor = previousFg;
                Console.BackgroundColor = previousBg;
            }
        }
    }
}
