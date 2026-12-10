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

// Sin comandos (doble clic) = menú guiado.
var guided = args.Length == 0;

try
{
    var cli = new CliArgs(args);
    return guided
        ? new Interactive(Commands.LoadConfig(cli)).Run()
        : new Commands(cli).Run();
}
catch (Exception ex) when (ex is UrbiException or IOException or UnauthorizedAccessException)
{
    var prefix = ex switch
    {
        UrbiException => "Error",
        IOException => "Error de archivo",
        _ => "Sin permiso",
    };
    Console.Error.WriteLine($"{prefix}: {ex.Message}");
    if (guided)
    {
        Interactive.Pause(); // que la ventana no se cierre sin leer el error
    }
    return ex is UrbiException ? 2 : 3;
}
