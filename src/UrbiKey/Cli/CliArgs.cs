namespace UrbiKey.Cli;

/// <summary>Comando, argumentos sueltos y opciones --algo [valor].</summary>
public sealed class CliArgs
{
    private static readonly HashSet<string> ValueOptions = ["--keyfile", "--vault", "--gen"];

    public string Command { get; }
    public List<string> Positional { get; } = [];
    public Dictionary<string, string?> Options { get; } = new(StringComparer.OrdinalIgnoreCase);

    public CliArgs(string[] args)
    {
        Command = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                Positional.Add(arg);
                continue;
            }

            string? value = null;
            var hasValue = ValueOptions.Contains(arg)
                           && i + 1 < args.Length
                           && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
            if (hasValue)
            {
                value = args[++i];
            }
            Options[arg] = value;
        }
    }

    public bool Has(string option) => Options.ContainsKey(option);

    public string? Get(string option) => Options.GetValueOrDefault(option);

    public string RequireName()
    {
        if (Positional.Count == 0)
        {
            throw new UrbiException($"Falta el nombre. Ejemplo: urbikey {Command} correo");
        }
        return Positional[0];
    }
}
