using UrbiKey.Cli;
using UrbiKey.Vault;

namespace UrbiKey.Tests;

public class ToolsLogicTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("123", true)]
    [InlineData("solominusculaslargas", true)]
    [InlineData("Clave-Larga-123", false)]
    [InlineData("MiPerro-Come-3-Arepas!", false)]
    public void Weak_passwords(string secret, bool weak)
    {
        Assert.Equal(weak, PasswordReview.WeakReason(secret) is not null);
    }

    [Fact]
    public void Review_finds_repeated_and_old()
    {
        var data = new VaultData();
        data.Entries.Add(new Entry { Name = "a", Secret = "Repetida#Clave1", SecretChanged = Now });
        data.Entries.Add(new Entry { Name = "b", Secret = "Repetida#Clave1", SecretChanged = Now });
        data.Entries.Add(new Entry { Name = "vieja", Secret = "Unica#Clave#999", SecretChanged = Now.AddDays(-200) });

        var items = PasswordReview.Run(data, Now);

        Assert.Equal(2, items.Count(i => i.Problem == Problem.Repeated));
        var old = Assert.Single(items, i => i.Problem == Problem.Old);
        Assert.Equal("vieja", old.Entry.Name);
        Assert.DoesNotContain(items, i => i.Detail.Contains("Repetida#Clave1"));
    }

    [Fact]
    public void History_keeps_last_three()
    {
        var e = new Entry { Secret = "c0" };
        for (var i = 1; i <= 5; i++)
        {
            e.ChangeSecret($"c{i}");
        }

        Assert.Equal("c5", e.Secret);
        Assert.Equal(["c4", "c3", "c2"], e.History.Select(h => h.Secret));
    }

    [Fact]
    public void Same_secret_does_not_add_history()
    {
        var e = new Entry { Secret = "igual" };
        e.ChangeSecret("igual");
        Assert.Empty(e.History);
    }

    [Fact]
    public void Firefox_csv_uses_host_as_name()
    {
        var entries = BrowserCsv.Parse(
            "\"url\",\"username\",\"password\",\"httpRealm\"\r\n\"https://www.github.com\",\"jorge\",\"x1\",\"\"\r\n");

        var e = Assert.Single(entries);
        Assert.Equal("github.com", e.Name);
        Assert.Equal("jorge", e.User);
        Assert.Null(e.Email);
    }

    [Fact]
    public void Csv_without_password_column_is_rejected()
    {
        Assert.Throws<UrbiException>(() => BrowserCsv.Parse("nombre,apellido\nJorge,Urbano\n"));
    }

    [Fact]
    public void Unique_name_adds_number()
    {
        var data = new VaultData();
        data.Entries.Add(new Entry { Name = "correo" });
        data.Entries.Add(new Entry { Name = "correo (2)" });

        Assert.Equal("Correo (3)", data.UniqueName("Correo"));
        Assert.Equal("banco", data.UniqueName("banco"));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 5)]
    [InlineData(3, 10)]
    [InlineData(4, 20)]
    [InlineData(20, 300)]
    public void Delay_grows_and_has_a_cap(int fails, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), UnlockGuard.DelayFor(fails));
    }
}
