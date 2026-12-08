using Domain.Entities;

namespace Application.IRepositories;

public interface IRefreshTokenRepository : IRepository<RefreshToken>
{
    Task<RefreshToken> GetRefreshTokenHashAsync(string tokenHash);
    Task<int> TryMarkAsUsedAsync(Guid refreshTokenId, DateTime now);
    Task<int> RevokeActiveRefreshTokensBySessionIdsAsync(DateTime now);
}
