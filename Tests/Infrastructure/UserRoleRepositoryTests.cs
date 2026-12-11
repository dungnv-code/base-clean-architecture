using Domain.Entities;
using Infrastructure.Repositories;

namespace Basebe.Tests.Infrastructure;

public class UserRoleRepositoryTests
{
    [Fact]
    public async Task GetRolesByUserIdAsync_ReturnsRolesOfUser()
    {
        await using var context = TestDbContextFactory.Create();

        var user = new User { Name = "Alice", Email = "alice@example.com" };
        var otherUser = new User { Name = "Bob", Email = "bob@example.com" };
        var admin = new Role { Name = "Admin", Code = "ADMIN" };
        var user2 = new Role { Name = "User", Code = "USER" };

        context.Users.AddRange(user, otherUser);
        context.Roles.AddRange(admin, user2);
        context.UserRoles.AddRange(
            new UserRole { UserId = user.Id, RoleId = admin.Id },
            new UserRole { UserId = otherUser.Id, RoleId = user2.Id });
        await context.SaveChangesAsync();

        var repo = new UserRoleRepository(context);

        var roles = await repo.GetRolesByUserIdAsync(user.Id);

        var role = Assert.Single(roles);
        Assert.Equal("Admin", role.Name);
        Assert.Equal("ADMIN", role.Code);
    }
}
