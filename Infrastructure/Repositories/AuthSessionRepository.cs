#nullable disable

using Application.IRepositories;
using Domain.Entities;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

public class AuthSessionRepository : Repository<AuthSession>, IAuthSessionRepository
{
    public AuthSessionRepository(AppDbContext context) : base(context) { }

    public async Task<AuthSession> GetByUserAndDeviceAsync(Guid userId, string deviceId)
    {
        var query = _dbSet.Where(x => x.UserId == userId && x.Status == AuthSessionStatus.Active && x.RevokedAt == null && x.ExpiresAt > DateTime.UtcNow && x.AbsoluteExpiresAt > DateTime.UtcNow);
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }
        return await query.OrderByDescending(x => x.LastUsedAt).FirstOrDefaultAsync();
    }

    public async Task<int> RevokeActiveSessionsAsync(DateTime now)
    {
        return await _dbSet.Where(x => x.Status == AuthSessionStatus.Active
        && x.RevokedAt == null && x.ExpiresAt > now && x.AbsoluteExpiresAt > now)
        .ExecuteUpdateAsync(setter => setter.SetProperty(x => x.RevokedAt, now)
        .SetProperty(x => x.RevokedReason, "Admin revoke all sessions")
        .SetProperty(x => x.TokenVersion, x => x.TokenVersion + 1)
        .SetProperty(x => x.Status, AuthSessionStatus.Revoked));
    }


}
