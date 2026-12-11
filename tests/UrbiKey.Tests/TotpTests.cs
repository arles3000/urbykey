using System.Text;
using UrbiKey.Crypto;

namespace UrbiKey.Tests;

public class TotpTests
{
    // Secreto de prueba del RFC 6238 (SHA-1).
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    public void Matches_rfc_6238_vectors(long unixSeconds, string expected)
    {
        Assert.Equal(expected, Totp.Compute(RfcSecret, unixSeconds / Totp.StepSeconds));
    }

    [Fact]
    public void Verify_accepts_current_and_neighbor_codes()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = now.ToUnixTimeSeconds() / Totp.StepSeconds;

        Assert.True(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step), now));
        Assert.True(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step - 1), now));
        Assert.True(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step + 1), now));
        Assert.False(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step + 5), now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("abcdef")]
    [InlineData("1234567")]
    public void Verify_rejects_bad_input(string code)
    {
        Assert.False(Totp.Verify(RfcSecret, code, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Match_returns_the_step_that_matched()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = now.ToUnixTimeSeconds() / Totp.StepSeconds;

        Assert.Equal(step - 1, Totp.Match(RfcSecret, Totp.Compute(RfcSecret, step - 1), now));
        Assert.Equal(step, Totp.Match(RfcSecret, Totp.Compute(RfcSecret, step), now));
        Assert.Equal(step + 1, Totp.Match(RfcSecret, Totp.Compute(RfcSecret, step + 1), now));
        Assert.Null(Totp.Match(RfcSecret, Totp.Compute(RfcSecret, step + 5), now));
    }

    [Fact]
    public void A_code_is_accepted_only_once()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = now.ToUnixTimeSeconds() / Totp.StepSeconds;

        Assert.False(Totp.AlreadyUsed(step, null, now));       // nunca se usó ninguno
        Assert.True(Totp.AlreadyUsed(step, step, now));        // el mismo otra vez
        Assert.True(Totp.AlreadyUsed(step - 1, step, now));    // uno anterior
        Assert.False(Totp.AlreadyUsed(step + 1, step, now));   // el siguiente sí sirve
    }

    [Fact]
    public void Last_used_in_the_future_does_not_block()
    {
        // La hora del PC estaba un día adelantada y se corrigió: el último usado quedó "en el futuro".
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = now.ToUnixTimeSeconds() / Totp.StepSeconds;
        var aDayAhead = step + (24 * 60 * 60 / Totp.StepSeconds);

        Assert.False(Totp.AlreadyUsed(step, aDayAhead, now));
    }

    [Fact]
    public void Base32_round_trip()
    {
        var secret = Totp.NewSecret();
        Assert.Equal(secret, Base32.Decode(Base32.Encode(secret)));
    }

    [Fact]
    public void Base32_known_value()
    {
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Base32.Encode(RfcSecret));
    }
}
