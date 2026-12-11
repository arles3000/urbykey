using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UrbiKey.Cli;

/// <summary>
/// Agranda la ventana al abrir, solo en la consola clásica (conhost).
/// En Windows Terminal no se toca: cambiar su ventana desde aquí la dejaba congelada (v1.8.1).
/// Para Windows Terminal: Configuración > Inicio > Modo de inicio > Maximizado.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class ConsoleWindow
{
    private const int SwMaximize = 3;

    public static void Maximize()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }
        try
        {
            var own = GetConsoleWindow();
            if (own != IntPtr.Zero && IsWindowVisible(own))
            {
                // Async: no espera a la ventana, así nunca se queda trabada.
                ShowWindowAsync(own, SwMaximize);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Sigue con el tamaño normal.
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GetConsoleWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hWnd);
}
