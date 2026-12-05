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
}



