using System.Runtime.InteropServices;

namespace UrbiKey.Cli;

/// <summary>
/// Cierre por inactividad en cualquier pantalla, no solo en el menú principal.
/// Mientras la bóveda está abierta, un reloj aparte mira cuándo fue la última tecla.
/// A los 5 minutos mete un Enter en la consola para soltar la pregunta que esté esperando,
/// y esa lectura lanza <see cref="IdleTimeoutException"/> en vez de seguir.
/// Toda lectura de teclado pasa por <see cref="AfterInput"/> (ConsoleIO, menús).
/// </summary>
internal static partial class IdleWatch
{
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    private static readonly Lock Gate = new();
    private static Timer? _timer;
    private static DateTime _lastInput;
    private static volatile bool _expired;

    /// <summary>Empieza a vigilar. Se llama al abrir o crear la bóveda.</summary>
    public static void Start()
    {
        lock (Gate)
        {
            _expired = false;
            _lastInput = DateTime.UtcNow;
            _timer ??= new Timer(_ => Tick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>Deja de vigilar. Se llama al cerrar la bóveda.</summary>
    public static void Stop()
    {
        lock (Gate)
        {
            _timer?.Dispose();
            _timer = null;
            _expired = false;
        }
    }

    /// <summary>Al terminar cada lectura de teclado: si ya pasaron los 5 minutos corta; si no, vuelve a contar.</summary>
    public static void AfterInput()
    {
        ThrowIfExpired();
        lock (Gate)
        {
            _lastInput = DateTime.UtcNow;
        }
    }

    public static void ThrowIfExpired()
    {
        if (_expired)
        {
            throw new IdleTimeoutException();
        }
    }

    /// <summary>Marca el cierre si ya pasó el tiempo. Devuelve true solo la vez que lo marca.</summary>
    internal static bool Expire(DateTime now)
    {
        lock (Gate)
        {
            if (_timer is null || _expired || now - _lastInput < Limit)
            {
                return false;
            }
            _expired = true;
            return true;
        }
    }

    private static void Tick()
    {
        if (Expire(DateTime.UtcNow))
        {
            PressEnter();
        }
    }

    /// <summary>Saca el teclado que haya quedado en la consola (el Enter que puso el reloj).</summary>
    public static void DrainInput()
    {
        if (Console.IsInputRedirected)
        {
            return;
        }
        while (Console.KeyAvailable)
        {
            Console.ReadKey(intercept: true);
        }
    }

    // ---------- Enter falso para soltar la lectura que espera ----------

    private const int StdInputHandle = -10;
    private const ushort KeyEvent = 0x0001;
    private const ushort VkReturn = 0x0D;
    private const ushort ScanReturn = 0x1C;

    [StructLayout(LayoutKind.Explicit, Size = 20)]
    private struct KeyInputRecord
    {
        [FieldOffset(0)] public ushort EventType;
        [FieldOffset(4)] public int KeyDown;
        [FieldOffset(8)] public ushort RepeatCount;
        [FieldOffset(10)] public ushort VirtualKeyCode;
        [FieldOffset(12)] public ushort VirtualScanCode;
        [FieldOffset(14)] public ushort UnicodeChar;
        [FieldOffset(16)] public uint ControlKeyState;
    }

    private static unsafe void PressEnter()
    {
        if (Console.IsInputRedirected)
        {
            return; // tubería (pruebas): no hay consola donde escribir
        }
        var input = GetStdHandle(StdInputHandle);
        if (input == IntPtr.Zero || input == new IntPtr(-1))
        {
            return;
        }
        var records = stackalloc KeyInputRecord[2];
        for (var i = 0; i < 2; i++)
        {
            records[i] = new KeyInputRecord
            {
                EventType = KeyEvent,
                KeyDown = i == 0 ? 1 : 0,
                RepeatCount = 1,
                VirtualKeyCode = VkReturn,
                VirtualScanCode = ScanReturn,
                UnicodeChar = '\r',
            };
        }
        WriteConsoleInputW(input, records, 2, out _);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GetStdHandle(int nStdHandle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool WriteConsoleInputW(IntPtr hConsoleInput, KeyInputRecord* lpBuffer, uint nLength, out uint lpNumberOfEventsWritten);
}
