using GymApp.Core;

namespace GymApp.Tests;

public class PasswordHasherTests
{
    [Fact] public void Verify_AcceptsCorrectPassword() =>
        Assert.True(PasswordHasher.Verify("hunter22!", PasswordHasher.Hash("hunter22!")));

    [Fact] public void Verify_RejectsWrongPassword() =>
        Assert.False(PasswordHasher.Verify("nope", PasswordHasher.Hash("hunter22!")));

    [Fact] public void Hash_IsSalted() =>
        Assert.NotEqual(PasswordHasher.Hash("same"), PasswordHasher.Hash("same"));

    [Fact] public void Hash_CarriesItsIterations_AndOldCountsStillVerify()
    {
        var old = PasswordHasher.Hash("hunter22!", 210_000);
        Assert.StartsWith("v1.210000.", old);
        Assert.True(PasswordHasher.Verify("hunter22!", old));
        Assert.StartsWith($"v1.{PasswordHasher.ServerIterations}.", PasswordHasher.Hash("hunter22!"));
    }

    [Fact] public void NeedsRehash_OnlyForFewerIterations()
    {
        Assert.True(PasswordHasher.NeedsRehash(PasswordHasher.Hash("x", 210_000)));
        Assert.False(PasswordHasher.NeedsRehash(PasswordHasher.Hash("x")));
        Assert.False(PasswordHasher.NeedsRehash("garbage"));
    }

    [Theory]
    [InlineData("")] [InlineData("garbage")] [InlineData("v2.600000.AAAAAAAAAAAAAAAAAAAAAA==.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("v1.abc.AAAA.BBBB")] [InlineData("v1.0.AAAAAAAAAAAAAAAAAAAAAA==.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("v1.2000000000.AAAAAAAAAAAAAAAAAAAAAA==.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("v1.600000.!!!.???")]
    public void Verify_RefusesUnknownOrDamagedHashes_WithoutThrowing(string stored) =>
        Assert.False(PasswordHasher.Verify("hunter22!", stored));
}
