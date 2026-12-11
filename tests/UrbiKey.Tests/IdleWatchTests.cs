using UrbiKey.Cli;

namespace UrbiKey.Tests;

/// <summary>
/// Cierre por inactividad. IdleWatch es estático: solo esta clase lo usa dentro del proceso de pruebas
/// (CliTests corre el .exe aparte), y xUnit no corre en paralelo las pruebas de una misma clase.
/// </summary>
public sealed class IdleWatchTests : IDisposable
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void Does_nothing_while_the_vault_is_closed()
    {
        IdleWatch.Stop();

        Assert.False(IdleWatch.Expire(DateTime.UtcNow + TimeSpan.FromHours(1)));
        IdleWatch.AfterInput(); // no lanza
    }

    [Fact]
    public void Five_minutes_without_input_closes()
    {
        IdleWatch.Start();

        Assert.False(IdleWatch.Expire(DateTime.UtcNow + IdleWatch.Limit - (5 * Second)));
        Assert.True(IdleWatch.Expire(DateTime.UtcNow + IdleWatch.Limit + Second));
        Assert.False(IdleWatch.Expire(DateTime.UtcNow + IdleWatch.Limit + Second)); // se marca una sola vez
        Assert.Throws<IdleTimeoutException>(() => IdleWatch.AfterInput());
        Assert.Throws<IdleTimeoutException>(() => IdleWatch.ThrowIfExpired());
    }

    [Fact]
    public void Closing_is_not_a_regular_error()
    {
        // Si heredara de UrbiException, el menú la atraparía y seguiría con la bóveda abierta.
        Assert.False(typeof(UrbiException).IsAssignableFrom(typeof(IdleTimeoutException)));
    }

    [Fact]
    public void Stop_clears_the_closed_state()
    {
        IdleWatch.Start();
        IdleWatch.Expire(DateTime.UtcNow + IdleWatch.Limit + Second);

        IdleWatch.Stop();

        IdleWatch.AfterInput(); // ya no lanza
    }

    public void Dispose() => IdleWatch.Stop();
}
