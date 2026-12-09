using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Application.Constants;
using Application.IServices;
using Application.Settings;
using Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
namespace Application.Services;

public class JwtTokenService : IJwtTokenService
{
    private static readonly JwtSecurityTokenHandler Handler = new();

    private readonly JwtSettings _jwt;
    private readonly SymmetricSecurityKey _key;
    private readonly SigningCredentials _credentials;

    public JwtTokenService(IOptions<JwtSettings> jwt)
    {
        _jwt = jwt.Value;
        _key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Secret));
        _credentials = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256);
    }

    public string GenerateAccessToken(User user, IEnumerable<string> roles, int TokenVersion, Guid SessionId)
    {
        ArgumentNullException.ThrowIfNull(user); // Kiểm tra user null
        ArgumentNullException.ThrowIfNull(roles); // Kiểm tra roles null

        var now = DateTime.UtcNow; // Thời gian hiện tại

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()), // Claim subject = user id
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()), // Id duy nhất của token
            new(JwtRegisteredClaimNames.Iat, // Thời gian phát hành token
                new DateTimeOffset(now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };

        // if (!string.IsNullOrWhiteSpace(user.Email))
        //     claims.Add(new(JwtRegisteredClaimNames.Email, user.Email)); // Claim email

        // if (!string.IsNullOrWhiteSpace(user.Name))
        //     claims.Add(new(JwtRegisteredClaimNames.Name, user.Name)); // Claim tên user

        claims.Add(new Claim(CustomClaimTypes.SessionId, SessionId.ToString()));
        claims.Add(new Claim(CustomClaimTypes.TokenVersion, TokenVersion.ToString()));

        claims.AddRange(
            roles.Where(r => !string.IsNullOrWhiteSpace(r)) // Lọc role rỗng
                 .Distinct(StringComparer.OrdinalIgnoreCase) // Loại trùng
                 .Select(r => new Claim(ClaimTypes.Role, r))); // Thêm claim role

        var token = new JwtSecurityToken(
            issuer: _jwt.Issuer, // Issuer token
            audience: _jwt.Audience, // Audience token
            claims: claims, // Danh sách claims
            notBefore: now, // Có hiệu lực từ now
            expires: now.AddMinutes(_jwt.ExpirationMinutes), // Thời gian hết hạn
            signingCredentials: _credentials); // Chữ ký token

        return Handler.WriteToken(token); // Trả về chuỗi JWT
    }

    public string ComputeSha256Hash(string rawData)
    {
        ArgumentNullException.ThrowIfNull(rawData);

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));
        return Convert.ToHexString(bytes);
    }

    public (string RawToken, string TokenHash, DateTime ExpiresAt) GenerateRefreshToken()
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

        var tokenHash = ComputeSha256Hash(rawToken);

        var expiresAt = DateTime.UtcNow.AddDays(_jwt.RefreshTokenExpirationDays);

        return (rawToken, tokenHash, expiresAt);
    }
}
