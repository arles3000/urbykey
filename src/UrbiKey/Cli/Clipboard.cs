using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UrbiKey.Cli;

/// <summary>
/// Portapapeles de Windows con la API nativa.
/// Marca el texto para que no entre al historial (Win+V) ni a la nube.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class Clipboard
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;

    public static void SetText(string text)
    {
        OpenWithRetry();
        try
        {
            if (!EmptyClipboard())
            {
                throw new UrbiException("No pude limpiar el portapapeles.");
            }
            SetGlobal(CfUnicodeText, text);
            // Formatos que Windows lee para no guardar el texto en historial ni nube.
            SetDword("ExcludeClipboardContentFromMonitorProcessing", 0);
            SetDword("CanIncludeInClipboardHistory", 0);
            SetDword("CanUploadToCloudClipboard", 0);
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>Borra el portapapeles solo si todavía tiene nuestro texto.</summary>
    public static void ClearIfEquals(string text)
    {
        OpenWithRetry();
        try
        {
            if (string.Equals(ReadText(), text, StringComparison.Ordinal))
            {
                EmptyClipboard();
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static string? ReadText()
    {
        var handle = GetClipboardData(CfUnicodeText);
        if (handle == IntPtr.Zero)
        {
            return null;
        }
        var ptr = GlobalLock(handle);
        try
        {
            return ptr == IntPtr.Zero ? null : Marshal.PtrToStringUni(ptr);
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    private static void SetGlobal(uint format, string text)
    {
        var bytes = (text.Length + 1) * 2;
        var handle = GlobalAlloc(GmemMoveable, (nuint)bytes);
        if (handle == IntPtr.Zero)
        {
            throw new UrbiException("Sin memoria para el portapapeles.");
        }
        var ptr = GlobalLock(handle);
        try
        {
            Marshal.Copy(text.ToCharArray(), 0, ptr, text.Length);
            Marshal.WriteInt16(ptr, text.Length * 2, 0);
        }
        finally
        {
            GlobalUnlock(handle);
        }
        if (SetClipboardData(format, handle) == IntPtr.Zero)
        {
            GlobalFree(handle);
            throw new UrbiException("No pude copiar al portapapeles.");
        }
    }

    private static void SetDword(string formatName, int value)
    {
        var format = RegisterClipboardFormatW(formatName);
        if (format == 0)
        {
            return;
        }
        var handle = GlobalAlloc(GmemMoveable, 4);
        if (handle == IntPtr.Zero)
        {
            return;
        }
        var ptr = GlobalLock(handle);
        Marshal.WriteInt32(ptr, value);
        GlobalUnlock(handle);
        if (SetClipboardData(format, handle) == IntPtr.Zero)
        {
            GlobalFree(handle);
        }
    }

    private static void OpenWithRetry()
    {
        for (var i = 0; i < 10; i++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                return;
            }
            Thread.Sleep(50);
        }
        throw new UrbiException("El portapapeles está ocupado por otro programa.");
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(IntPtr hWndNewOwner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr GetClipboardData(uint uFormat);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string lpszFormat);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalAlloc(uint uFlags, nuint dwBytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalLock(IntPtr hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(IntPtr hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalFree(IntPtr hMem);
}
