using UrbiKey.Vault;

namespace UrbiKey.Tests;

public class ValidationTests
{
    [Theory]
    [InlineData("https://github.com", "https://github.com/")]
    [InlineData("github.com", "https://github.com/")]
    [InlineData("http://intranet.empresa.co/login?x=1", "http://intranet.empresa.co/login?x=1")]
    [InlineData("  portal.banco.com/  ", "https://portal.banco.com/")]
    [InlineData("http://localhost:8080", "http://localhost:8080/")]
    public void Valid_urls(string input, string expected)
    {
        Assert.Equal(expected, Validation.NormalizeUrl(input));
    }

    [Theory]
    [InlineData("hola")]
    [InlineData("no es web")]
    [InlineData("ftp://sitio.com")]
    [InlineData("https://")]
    [InlineData("sitio..com")]
    [InlineData(".com")]
    public void Invalid_urls(string input)
    {
        Assert.Null(Validation.NormalizeUrl(input));
    }

    [Theory]
    [InlineData("jorge@correo.com")]
    [InlineData("j.urbano+trabajo@empresa.com.co")]
    [InlineData(" jorge@correo.com ")]
    public void Valid_emails(string input)
    {
        Assert.Equal(input.Trim(), Validation.NormalizeEmail(input));
    }

    [Theory]
    [InlineData("jorge")]
    [InlineData("jorge@")]
    [InlineData("@correo.com")]
    [InlineData("jorge@correo")]
    [InlineData("jorge urbano@correo.com")]
    [InlineData("jorge..u@correo.com")]
    [InlineData("jorge@correo.c")]
    public void Invalid_emails(string input)
    {
        Assert.Null(Validation.NormalizeEmail(input));
    }
}
