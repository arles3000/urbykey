using System.Security.Cryptography;
using System.Text;

namespace UrbiKey.Cli;

public static class ConsoleIO
{
    /// <summary>Lo que devuelve ReadSecret cuando se presiona Ctrl+T (con allowCtrlT).</summary>
    public const byte CtrlTMarker = 0x14;

    /// <summary>
    /// Lee un secreto sin mostrarlo. Devuelve bytes UTF-8; el que llama los borra.
    /// Con allowCtrlT, Ctrl+T descarta lo escrito y devuelve [CtrlTMarker].
    /// </summary>
    public static byte[] ReadSecret(string prompt, bool allowCtrlT = false)
    {
        Console.Write(prompt);
        if (Console.IsInputRedirected)
        {
            // Algunas tuberías mandan una marca BOM al inicio; no es parte de la clave.
            var line = (ReadLineWatched() ?? "").TrimStart('\uFEFF');
            return Encoding.UTF8.GetBytes(line);
        }

        var buffer = new char[256];
        var length = 0;
        try
        {
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    break;
                }
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (length > 0)
                    {
                        buffer[--length] = '\0';
                        Console.Write("\b \b");
                    }
                    continue;
                }
                if (allowCtrlT && key.Key == ConsoleKey.T && key.Modifiers.HasFlag(ConsoleModifiers.Control))
                {
                    Console.WriteLine();
                    IdleWatch.AfterInput();
                    return [CtrlTMarker];
                }
                if (char.IsControl(key.KeyChar))
                {
                    continue;
                }
                if (length == buffer.Length)
                {
                    var bigger = new char[buffer.Length * 2];
                    buffer.AsSpan(0, length).CopyTo(bigger);
                    Array.Clear(buffer);
                    buffer = bigger;
                }
                buffer[length++] = key.KeyChar;
                Console.Write('*');
            }
            Console.WriteLine();
            IdleWatch.AfterInput(); // si el Enter lo puso el reloj de inactividad, corta aquí
            return Encoding.UTF8.GetBytes(buffer, 0, length);
        }
        finally
        {
            Array.Clear(buffer);
        }
    }

    /// <summary>Pide el secreto dos veces y revisa que coincidan. Enter sin escribir nada = volver (CancelledException).</summary>
    public static byte[] ReadNewSecret(string prompt, int minLength)
    {
        while (true)
        {
            var first = ReadSecret(prompt);
            if (first.Length == 0)
            {
                throw new CancelledException();
            }
            var second = ReadSecret("Repítela: ");
            var same = CryptographicOperations.FixedTimeEquals(first, second);
            CryptographicOperations.ZeroMemory(second);

            if (!same)
            {
                CryptographicOperations.ZeroMemory(first);
                Console.WriteLine("No coinciden. Intenta otra vez.");
                continue;
            }
            if (Encoding.UTF8.GetCharCount(first) < minLength)
            {
                CryptographicOperations.ZeroMemory(first);
                Console.WriteLine($"Muy corta. Usa al menos {minLength} caracteres.");
                continue;
            }
            return first;
        }
    }

    public static string? ReadOptional(string prompt)
    {
        Console.Write(prompt);
        var line = ReadLineWatched()?.TrimStart('\uFEFF').Trim();
        return string.IsNullOrEmpty(line) ? null : line;
    }

    public static bool Confirm(string prompt)
    {
        Console.Write($"{prompt} (s/n): ");
        var answer = ReadLineWatched()?.Trim().ToLowerInvariant();
        return answer is "s" or "si" or "sí" or "y" or "yes";
    }

    /// <summary>Espera Enter. Con la bóveda abierta, a los 5 minutos sin uso corta (ver IdleWatch).</summary>
    public static void WaitForEnter() => ReadLineWatched();

    /// <summary>Toda lectura de línea pasa por aquí para que el cierre por inactividad funcione en cualquier pantalla.</summary>
    private static string? ReadLineWatched()
    {
        var line = Console.ReadLine();
        IdleWatch.AfterInput();
        return line;
    }
}
