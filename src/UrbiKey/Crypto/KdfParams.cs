namespace UrbiKey.Crypto;

/// <summary>Costo de Argon2id. Se guarda en la cabecera del archivo.</summary>
public sealed record KdfParams(int MemoryKiB, int Iterations, int Parallelism)
{
    /// <summary>64 MiB, 3 pasadas, 4 hilos.</summary>
    public static KdfParams Default { get; } = new(65536, 3, 4);

    public const int MinMemoryKiB = 8192;
    public const int MaxMemoryKiB = 1024 * 1024;

    public void Validate()
    {
        var ok = MemoryKiB is >= MinMemoryKiB and <= MaxMemoryKiB
                 && Iterations is >= 1 and <= 100
                 && Parallelism is >= 1 and <= 16;
        if (!ok)
        {
            throw new UrbiException("La cabecera del archivo tiene valores no válidos.");
        }
    }
}
