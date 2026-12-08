using Domain.Entities;

namespace Application.IRepositories;

public interface IAuthSessionRepository : IRepository<AuthSession>
{
    Task<AuthSession?> GetByUserAndDeviceAsync(Guid userId, string? deviceId);
    Task<int> RevokeActiveSessionsAsync(DateTime now);
}
