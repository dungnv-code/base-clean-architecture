using Domain.Entities;

namespace Application.IRepositories;

public interface IRefreshTokenRepository : IRepository<RefreshToken>
{
    Task<RefreshToken> GetRefreshTokenHashAsync(string tokenHash);
}
