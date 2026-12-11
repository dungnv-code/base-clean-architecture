using Application.Helpers;

namespace Basebe.Tests.Helpers;

public class HashPassTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void HashPassword_InvalidInput_Throws(string? password)
    {
        Assert.ThrowsAny<ArgumentException>(() => HashPass.HashPassword(password!));
    }

    [Fact]
    public void HashPassword_ThenVerify_CorrectPassword_ReturnsTrue()
    {
        var hash = HashPass.HashPassword("P@ssw0rd!");

        Assert.True(HashPass.VerifyPassword(hash, "P@ssw0rd!"));
    }

    [Fact]
    public void VerifyPassword_WrongPassword_ReturnsFalse()
    {
        var hash = HashPass.HashPassword("P@ssw0rd!");

        Assert.False(HashPass.VerifyPassword(hash, "wrong"));
    }

    [Fact]
    public void VerifyPassword_EmptyInputs_ReturnsFalse()
    {
        Assert.False(HashPass.VerifyPassword("", "abc"));
        Assert.False(HashPass.VerifyPassword("hash", ""));
        Assert.False(HashPass.VerifyPassword(null!, null!));
    }

    [Fact]
    public void HashPassword_SamePassword_ProducesDifferentHashes_BothVerify()
    {
        var h1 = HashPass.HashPassword("same-password");
        var h2 = HashPass.HashPassword("same-password");

        Assert.NotEqual(h1, h2);
        Assert.True(HashPass.VerifyPassword(h1, "same-password"));
        Assert.True(HashPass.VerifyPassword(h2, "same-password"));
    }
}
