#nullable disable
using Application.IRepositories;
using Domain.Entities;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

class RefreshTokenRepository : Repository<RefreshToken>, IRefreshTokenRepository
{
    public RefreshTokenRepository(AppDbContext context) : base(context) { }

    public async Task<RefreshToken> GetRefreshTokenHashAsync(string tokenHash)
    {
        return await _dbSet.FirstOrDefaultAsync(x => x.TokenHash == tokenHash);
    }

    public async Task<int> TryMarkAsUsedAsync(
    Guid refreshTokenId,
    DateTime now)
    {
        return await _dbSet
            .Where(x =>
                x.Id == refreshTokenId &&
                x.UsedAt == null &&
                x.RevokedAt == null &&
                x.ExpiresAt > now)
        .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.UsedAt, now));
    }

    public async Task<int> RevokeActiveRefreshTokensBySessionIdsAsync(DateTime now)
    {
        return await _dbSet
            .Where(x =>
                x.UsedAt == null &&
                x.RevokedAt == null &&
                x.ExpiresAt > now)
        .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAt, now)
        .SetProperty(x => x.RevokedReason, "Admin revoke all refresh tokens"));
    }
}
