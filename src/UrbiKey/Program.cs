using System.Text;
using UrbiKey;
using UrbiKey.Cli;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("UrbiKey por ahora solo funciona en Windows.");
    return 1;
}

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

try
{
    return new Commands(new CliArgs(args)).Run();
}
catch (UrbiException ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 2;
}
catch (IOException ex)
{
    Console.Error.WriteLine($"Error de archivo: {ex.Message}");
    return 3;
}
catch (UnauthorizedAccessException ex)
{
    Console.Error.WriteLine($"Sin permiso: {ex.Message}");
    return 3;
}
