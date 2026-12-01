using Domain.Entities;

public interface IJwtTokenService
{
    string GenerateAccessToken(User user, IEnumerable<string> roles);
    (string RawToken, string TokenHash, DateTime ExpiresAt) GenerateRefreshToken();
}
