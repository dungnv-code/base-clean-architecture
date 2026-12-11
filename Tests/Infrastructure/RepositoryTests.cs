using Domain.Entities;
using Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Basebe.Tests.Infrastructure;

public class RepositoryTests
{
    [Fact]
    public async Task CreateAsync_PersistsEntityAndSetsTimestamps()
    {
        await using var context = TestDbContextFactory.Create();
        var repo = new Repository<Role>(context);
        var role = new Role { Name = "Admin", Code = "ADMIN" };

        var created = await repo.CreateAsync(role);

        Assert.Equal(role.Id, created.Id);
        Assert.NotEqual(default, created.CreatedAt);
        Assert.NotEqual(default, created.UpdatedAt);
        Assert.Equal(1, await context.Roles.CountAsync());
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsEntityOrNull()
    {
        await using var context = TestDbContextFactory.Create();
        var repo = new Repository<Role>(context);
        var role = await repo.CreateAsync(new Role { Name = "Admin", Code = "ADMIN" });

        Assert.Equal(role.Id, (await repo.GetByIdAsync(role.Id))!.Id);
        Assert.Equal(role.Id, (await repo.GetByIdAsNoTrackingAsync(role.Id))!.Id);
        Assert.Null(await repo.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetListAsync_FiltersAndPaginates()
    {
        await using var context = TestDbContextFactory.Create();
        var repo = new Repository<Role>(context);
        await repo.CreateRangeAsync(new List<Role>
        {
            new() { Name = "Admin", Code = "ADMIN" },
            new() { Name = "User", Code = "USER" },
            new() { Name = "Guest", Code = "GUEST" }
        });

        var all = await repo.GetListAsync();
        Assert.Equal(3, all.Count);

        var filtered = await repo.GetListAsync(r => r.Code == "USER");
        Assert.Single(filtered);

        var paged = await repo.GetListAsync(take: 2);
        Assert.Equal(2, paged.Count);
    }

    [Fact]
    public async Task CountAndAny_Work()
    {
        await using var context = TestDbContextFactory.Create();
        var repo = new Repository<Role>(context);
        await repo.CreateRangeAsync(new List<Role>
        {
            new() { Name = "Admin", Code = "ADMIN" },
            new() { Name = "User", Code = "USER" }
        });

        Assert.Equal(2, await repo.CountAsync());
        Assert.Equal(1, await repo.CountAsync(r => r.Code == "USER"));
        Assert.True(await repo.AnyAsync(r => r.Code == "ADMIN"));
        Assert.False(await repo.AnyAsync(r => r.Code == "MISSING"));
    }

    [Fact]
    public async Task UpdateAsync_UpdatesEntity()
    {
        await using var context = TestDbContextFactory.Create();
        var repo = new Repository<Role>(context);
        var role = await repo.CreateAsync(new Role { Name = "Admin", Code = "ADMIN" });

        role.Name = "Super Admin";
        await repo.UpdateAsync(role);

        Assert.Equal("Super Admin", (await repo.GetByIdAsNoTrackingAsync(role.Id))!.Name);
    }

    [Fact]
    public async Task DeleteAsync_ReturnsTrueWhenFound_FalseOtherwise()
    {
        await using var context = TestDbContextFactory.Create();
        var repo = new Repository<Role>(context);
        var role = await repo.CreateAsync(new Role { Name = "Admin", Code = "ADMIN" });

        Assert.True(await repo.DeleteAsync(role.Id));
        Assert.False(await repo.DeleteAsync(Guid.NewGuid()));
        Assert.Equal(0, await repo.CountAsync());
    }
}
