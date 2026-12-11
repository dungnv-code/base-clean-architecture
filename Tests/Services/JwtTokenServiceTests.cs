using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Application.Constants;
using Application.Services;
using Application.Settings;
using Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Basebe.Tests.Services;

public class JwtTokenServiceTests
{
    private static readonly string[] AdminRoles = { "Admin" };
    private static readonly string[] RolesWithDuplicates = { "Admin", "User", "Admin", "", " " };

    private static JwtSettings CreateSettings() => new()
    {
        Secret = "unit-test-secret-key-that-is-long-enough-0123456789",
        Issuer = "test-issuer",
        Audience = "test-audience",
        ExpirationMinutes = 15,
        RefreshTokenExpirationDays = 7
    };

    private static JwtTokenService CreateSut(JwtSettings? settings = null)
        => new(Options.Create(settings ?? CreateSettings()));

    [Fact]
    public void ComputeSha256Hash_KnownValue_ReturnsUppercaseHex()
    {
        var sut = CreateSut();

        Assert.Equal(
            "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD",
            sut.ComputeSha256Hash("abc"));
    }

    [Fact]
    public void ComputeSha256Hash_Null_Throws()
    {
        var sut = CreateSut();

        Assert.Throws<ArgumentNullException>(() => sut.ComputeSha256Hash(null!));
    }

    [Fact]
    public void GenerateRefreshToken_ReturnsConsistentHashAndExpiry()
    {
        var settings = CreateSettings();
        var sut = CreateSut(settings);

        var before = DateTime.UtcNow;
        var result = sut.GenerateRefreshToken();
        var after = DateTime.UtcNow;

        Assert.False(string.IsNullOrWhiteSpace(result.RawToken));
        Assert.Equal(sut.ComputeSha256Hash(result.RawToken), result.TokenHash);
        Assert.InRange(result.ExpiresAt, before.AddDays(settings.RefreshTokenExpirationDays).AddSeconds(-1),
            after.AddDays(settings.RefreshTokenExpirationDays).AddSeconds(1));
    }

    [Fact]
    public void GenerateRefreshToken_TwoCalls_AreDifferent()
    {
        var sut = CreateSut();

        var a = sut.GenerateRefreshToken();
        var b = sut.GenerateRefreshToken();

        Assert.NotEqual(a.RawToken, b.RawToken);
        Assert.NotEqual(a.TokenHash, b.TokenHash);
    }

    [Fact]
    public void GenerateAccessToken_NullUser_Throws()
    {
        var sut = CreateSut();

        Assert.Throws<ArgumentNullException>(() =>
            sut.GenerateAccessToken(null!, AdminRoles, 0, Guid.NewGuid()));
    }

    [Fact]
    public void GenerateAccessToken_NullRoles_Throws()
    {
        var sut = CreateSut();

        Assert.Throws<ArgumentNullException>(() =>
            sut.GenerateAccessToken(new User(), null!, 0, Guid.NewGuid()));
    }

    [Fact]
    public void GenerateAccessToken_ContainsExpectedClaims_AndValidates()
    {
        var settings = CreateSettings();
        var sut = CreateSut(settings);
        var user = new User { Id = Guid.NewGuid() };
        var sessionId = Guid.NewGuid();

        var token = sut.GenerateAccessToken(user, RolesWithDuplicates, 3, sessionId);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = settings.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Secret)),
            ClockSkew = TimeSpan.FromSeconds(5),
            RoleClaimType = ClaimTypes.Role
        };

        var principal = handler.ValidateToken(token, parameters, out _);

        Assert.Equal(user.Id.ToString(), principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
        Assert.Equal(sessionId.ToString(), principal.FindFirst(CustomClaimTypes.SessionId)?.Value);
        Assert.Equal("3", principal.FindFirst(CustomClaimTypes.TokenVersion)?.Value);

        var roles = principal.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();
        Assert.Equal(2, roles.Length);
        Assert.Contains("Admin", roles);
        Assert.Contains("User", roles);

        var parsed = handler.ReadJwtToken(token);
        Assert.Equal(settings.Issuer, parsed.Issuer);
        Assert.Contains(settings.Audience, parsed.Audiences);
        Assert.InRange(parsed.ValidTo, DateTime.UtcNow.AddMinutes(settings.ExpirationMinutes).AddSeconds(-5),
            DateTime.UtcNow.AddMinutes(settings.ExpirationMinutes).AddSeconds(5));
    }
}
