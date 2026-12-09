using Domain.Entities;

namespace Application.IServices;

public interface IJwtTokenService
{
    string GenerateAccessToken(User user, IEnumerable<string> roles, int TokenVersion, Guid SessionId);

    string ComputeSha256Hash(string rawData);
    (string RawToken, string TokenHash, DateTime ExpiresAt) GenerateRefreshToken();
}
