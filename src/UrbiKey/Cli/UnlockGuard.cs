namespace UrbiKey.Cli;

/// <summary>
/// Espera tras fallar: cada intento fallido hace esperar más antes del siguiente.
/// 1 fallo: nada. 2: 5 s. 3: 10 s. 4: 20 s... hasta 5 minutos. Se reinicia al entrar bien.
/// Frena a quien prueba claves en este PC. La protección fuerte contra copias del archivo es Argon2id.
/// </summary>
public static class UnlockGuard
{
    public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(5);

    public static TimeSpan DelayFor(int fails)
    {
        if (fails < 2)
        {
            return TimeSpan.Zero;
        }
        var seconds = 5 * Math.Pow(2, Math.Min(fails - 2, 10));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxDelay.TotalSeconds));
    }

    public static TimeSpan Remaining(AppConfig config, DateTimeOffset now)
    {
        if (config.LastFailedAt is not { } last)
        {
            return TimeSpan.Zero;
        }
        var left = last + DelayFor(config.FailedAttempts) - now;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>Si toca esperar, muestra la cuenta regresiva.</summary>
    public static void WaitIfLocked(AppConfig config)
    {
        var left = Remaining(config, DateTimeOffset.Now);
        if (left <= TimeSpan.Zero)
        {
            return;
        }
        Console.WriteLine($"Hubo {config.FailedAttempts} intentos fallidos. Por seguridad, espera un momento.");
        for (var s = (int)Math.Ceiling(left.TotalSeconds); s > 0; s--)
        {
            Console.Write($"\rPuedes intentar de nuevo en {s,3} s ");
            Thread.Sleep(1000);
        }
        Console.WriteLine("\rYa puedes intentar de nuevo.          ");
    }

    public static void RecordFailure(AppConfig config)
    {
        config.FailedAttempts++;
        config.LastFailedAt = DateTimeOffset.Now;
        TrySave(config);
    }

    public static void RecordSuccess(AppConfig config)
    {
        if (config.FailedAttempts == 0 && config.LastFailedAt is null)
        {
            return;
        }
        config.FailedAttempts = 0;
        config.LastFailedAt = null;
        TrySave(config);
    }

    private static void TrySave(AppConfig config)
    {
        try
        {
            config.Save();
        }
        catch (IOException)
        {
            // Si no se puede guardar el contador, la app sigue igual.
        }
    }
}
