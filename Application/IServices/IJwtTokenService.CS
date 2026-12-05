using Domain.Entities;

public interface IJwtTokenService
{
    string GenerateAccessToken(User user, IEnumerable<string> roles, int TokenVersion);

    string ComputeSha256Hash(string rawData);
    (string RawToken, string TokenHash, DateTime ExpiresAt) GenerateRefreshToken();
}
