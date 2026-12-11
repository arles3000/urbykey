using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace UrbiKey.Cli;

/// <summary>Agranda la ventana al abrir: consola clásica o Windows Terminal.</summary>
[SupportedOSPlatform("windows")]
internal static partial class ConsoleWindow
{
    private const int SwMaximize = 3;
    private const string TerminalClass = "CASCADIA_HOSTING_WINDOW_CLASS";

    public static void Maximize()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }
        try
        {
            // Consola clásica (conhost): su propia ventana.
            var own = GetConsoleWindow();
            if (own != IntPtr.Zero && IsWindowVisible(own))
            {
                ShowWindow(own, SwMaximize);
                return;
            }

            // Windows Terminal: la ventana de adelante, solo si es la de UrbiKey.
            for (var i = 0; i < 10; i++)
            {
                var front = GetForegroundWindow();
                if (IsOurTerminal(front))
                {
                    ShowWindow(front, SwMaximize);
                    return;
                }
                Thread.Sleep(50);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Si Windows no deja, sigue con el tamaño normal.
        }
    }

    private static bool IsOurTerminal(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }
        var cls = new StringBuilder(256);
        GetClassNameW(hwnd, cls, cls.Capacity);
        if (cls.ToString() != TerminalClass)
        {
            return false;
        }
        var title = new StringBuilder(512);
        GetWindowTextW(hwnd, title, title.Capacity);
        return title.ToString().Contains("UrbiKey", StringComparison.Ordinal);
    }

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GetConsoleWindow();

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
}
