using UrbiKey.Vault;

namespace UrbiKey.Tests;

public class VaultDataTests
{
    private static VaultData Sample()
    {
        var data = new VaultData();
        data.Entries.Add(new Entry { Name = "banco", User = "maria", Url = "https://banco.test" });
        data.Entries.Add(new Entry { Name = "correo", User = "maria@mail.test" });
        data.Entries.Add(new Entry { Name = "github", Notes = "Cuenta de código" });
        data.Entries.Add(new Entry { Name = "azure", User = "admin" });
        return data;
    }

    [Fact]
    public void Ordered_puts_most_used_first_then_name()
    {
        var data = Sample();
        var github = data.Find("github")!;
        github.MarkUsed();
        github.MarkUsed();
        data.Find("correo")!.MarkUsed();

        var names = data.Ordered().Select(e => e.Name).ToList();

        Assert.Equal(["github", "correo", "azure", "banco"], names);
    }

    [Fact]
    public void Tie_in_uses_goes_to_last_used()
    {
        var data = Sample();
        var banco = data.Find("banco")!;
        var azure = data.Find("azure")!;
        banco.UseCount = azure.UseCount = 3;
        banco.LastUsed = DateTimeOffset.Now.AddDays(-1);
        azure.LastUsed = DateTimeOffset.Now;

        Assert.Equal("azure", data.Ordered()[0].Name);
    }

    [Theory]
    [InlineData("COR", new[] { "correo" })]
    [InlineData("maria", new[] { "banco", "correo" })]
    [InlineData("codigo", new[] { "github" })] // sin tilde encuentra "código"
    [InlineData("banco.test", new[] { "banco" })]
    [InlineData("nada", new string[0])]
    public void Search_looks_in_name_user_web_and_notes(string text, string[] expected)
    {
        Assert.Equal(expected, Sample().Search(text).Select(e => e.Name).ToArray());
    }

    [Fact]
    public void Search_never_looks_inside_the_secret()
    {
        var data = Sample();
        data.Find("banco")!.Secret = "clave-super-secreta";

        Assert.Empty(data.Search("super-secreta"));
    }
}
