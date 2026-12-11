using Application.DTOs.User;
using Domain.Entities;
using Infrastructure.Persistence;
using Infrastructure.Repositories;

namespace Basebe.Tests.Infrastructure;

public class UserRepositoryTests
{
    private static async Task<(AppDbContext Context, UserRepository Repo)> SeedAsync()
    {
        var context = TestDbContextFactory.Create();
        var repo = new UserRepository(context);
        await repo.CreateRangeAsync(new List<User>
        {
            new() { Name = "Alice", Email = "alice@example.com", PhoneNumber = "111" },
            new() { Name = "Bob", Email = "bob@example.com", PhoneNumber = "222" },
            new() { Name = "Carol", Email = "carol@other.com", PhoneNumber = "333" }
        });
        return (context, repo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetByEmailAsync_Empty_ReturnsNull(string email)
    {
        var (context, repo) = await SeedAsync();
        await using var _ = context;

        Assert.Null(await repo.GetByEmailAsync(email));
    }

    [Fact]
    public async Task GetByEmailAsync_Existing_ReturnsUser()
    {
        var (context, repo) = await SeedAsync();
        await using var _ = context;

        var user = await repo.GetByEmailAsync("bob@example.com");

        Assert.NotNull(user);
        Assert.Equal("Bob", user!.Name);
    }

    [Fact]
    public async Task GetListAsync_NoKeyword_ReturnsAllWithTotal()
    {
        var (context, repo) = await SeedAsync();
        await using var _ = context;

        var result = await repo.GetListAsync(new UserQueryDTO());

        Assert.Equal(3, result.Total);
        Assert.Equal(3, result.Items.Count);
    }

    [Fact]
    public async Task GetListAsync_Keyword_MatchesNameEmailOrPhone()
    {
        var (context, repo) = await SeedAsync();
        await using var _ = context;

        var result = await repo.GetListAsync(new UserQueryDTO { Keyword = "example.com" });

        Assert.Equal(2, result.Total);
        Assert.All(result.Items, u => Assert.Contains("example.com", u.Email));
    }

    [Fact]
    public async Task GetListAsync_Pagination_LimitsItemsButKeepsTotal()
    {
        var (context, repo) = await SeedAsync();
        await using var _ = context;

        var result = await repo.GetListAsync(new UserQueryDTO { Page = 1, PageSize = 2 });

        Assert.Equal(3, result.Total);
        Assert.Equal(2, result.Items.Count);
    }
}
