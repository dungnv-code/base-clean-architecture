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
        var query = _dbSet.Where(x => x.UserId == userId && x.Status == AuthSessionStatus.Active && x.RevokedAt == null  && x.ExpiresAt > DateTime.UtcNow && x.AbsoluteExpiresAt > DateTime.UtcNow);
        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            var value = deviceId.Trim();
            query = query.Where(x => x.DeviceId == value);
        }
        return await query.OrderByDescending(x => x.LastUsedAt).FirstOrDefaultAsync();
    }
}
