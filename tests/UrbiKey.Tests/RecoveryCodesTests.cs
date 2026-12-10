using UrbiKey.Crypto;

namespace UrbiKey.Tests;

public class RecoveryCodesTests
{
    [Fact]
    public void Generates_eight_unique_codes_with_format()
    {
        var codes = RecoveryCodes.Generate();

        Assert.Equal(RecoveryCodes.Count, codes.Count);
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.All(codes, c => Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", c));
    }

    [Fact]
    public void Each_code_works_only_once()
    {
        var codes = RecoveryCodes.Generate();
        var hashes = codes.Select(RecoveryCodes.Hash).ToList();

        Assert.True(RecoveryCodes.TryUse(hashes, codes[3]));
        Assert.Equal(7, hashes.Count);
        Assert.False(RecoveryCodes.TryUse(hashes, codes[3]));
    }

    [Fact]
    public void Accepts_lowercase_and_no_dash()
    {
        var code = RecoveryCodes.Generate()[0];
        var hashes = new List<string> { RecoveryCodes.Hash(code) };

        Assert.True(RecoveryCodes.TryUse(hashes, code.Replace("-", " ").ToLowerInvariant()));
    }

    [Fact]
    public void Rejects_unknown_or_short_input()
    {
        var hashes = RecoveryCodes.Generate().Select(RecoveryCodes.Hash).ToList();

        Assert.False(RecoveryCodes.TryUse(hashes, "AAAA-AAAA"));
        Assert.False(RecoveryCodes.TryUse(hashes, "123456"));
        Assert.Equal(8, hashes.Count);
    }
}
