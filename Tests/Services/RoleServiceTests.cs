using System.Linq.Expressions;
using Application.DTOs.Role;
using Application.IRepositories;
using Application.Services;
using Domain.Entities;
using Moq;

namespace Basebe.Tests.Services;

public class RoleServiceTests
{
    private static (RoleService Sut, Mock<IRepository<Role>> Repo) Create()
    {
        var repo = new Mock<IRepository<Role>>();
        return (new RoleService(repo.Object), repo);
    }

    [Fact]
    public async Task GetByIdAsync_Existing_ReturnsSuccess()
    {
        var (sut, repo) = Create();
        var role = new Role { Id = Guid.NewGuid(), Name = "Admin", Code = "ADMIN" };
        repo.Setup(r => r.GetByIdAsync(role.Id)).ReturnsAsync(role);

        var result = await sut.GetByIdAsync(role.Id);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("Admin", result.Data!.Name);
        Assert.Equal("ADMIN", result.Data.Code);
    }

    [Fact]
    public async Task GetByIdAsync_Missing_ReturnsFail()
    {
        var (sut, repo) = Create();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((Role)null!);

        var result = await sut.GetByIdAsync(Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task CreateAsync_TrimsAndReturnsSuccess()
    {
        var (sut, repo) = Create();
        repo.Setup(r => r.CreateAsync(It.IsAny<Role>()))
            .ReturnsAsync((Role r) => r);

        var result = await sut.CreateAsync(new RoleDTO { Name = "  Admin  ", Code = "  ADMIN  " });

        Assert.True(result.Success);
        Assert.Equal("Admin", result.Data!.Name);
        Assert.Equal("ADMIN", result.Data.Code);
    }

    [Theory]
    [InlineData("", "ADMIN")]
    [InlineData("Admin", "")]
    public async Task CreateAsync_EmptyFields_Throw(string name, string code)
    {
        var (sut, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sut.CreateAsync(new RoleDTO { Name = name, Code = code }));
    }

    [Fact]
    public async Task UpdateAsync_Existing_UpdatesAndReturnsSuccess()
    {
        var (sut, repo) = Create();
        var role = new Role { Id = Guid.NewGuid(), Name = "Old", Code = "OLD" };
        repo.Setup(r => r.GetByIdAsync(role.Id)).ReturnsAsync(role);
        repo.Setup(r => r.UpdateAsync(It.IsAny<Role>())).ReturnsAsync((Role r) => r);

        var result = await sut.UpdateAsync(role.Id, new RoleDTO { Name = "New", Code = "NEW" });

        Assert.True(result.Success);
        Assert.Equal("New", result.Data!.Name);
        Assert.Equal("NEW", result.Data.Code);
    }

    [Fact]
    public async Task UpdateAsync_Missing_ThrowsKeyNotFound()
    {
        var (sut, repo) = Create();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((Role)null!);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            sut.UpdateAsync(Guid.NewGuid(), new RoleDTO { Name = "New", Code = "NEW" }));
    }

    [Fact]
    public async Task DeleteAsync_Existing_ReturnsSuccess()
    {
        var (sut, repo) = Create();
        var role = new Role { Id = Guid.NewGuid() };
        repo.Setup(r => r.GetByIdAsync(role.Id)).ReturnsAsync(role);
        repo.Setup(r => r.DeleteAsync(role.Id)).ReturnsAsync(true);

        var result = await sut.DeleteAsync(role.Id);

        Assert.True(result.Success);
        Assert.True(result.Data);
    }

    [Fact]
    public async Task DeleteAsync_Missing_ThrowsKeyNotFound()
    {
        var (sut, repo) = Create();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((Role)null!);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => sut.DeleteAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetListAsync_ReturnsItemsAndMetadata()
    {
        var (sut, repo) = Create();
        var roles = new List<Role>
        {
            new() { Name = "Admin", Code = "ADMIN" },
            new() { Name = "User", Code = "USER" }
        };
        repo.Setup(r => r.GetListAsync(
                It.IsAny<Expression<Func<Role, bool>>>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(roles);
        repo.Setup(r => r.CountAsync(It.IsAny<Expression<Func<Role, bool>>>())).ReturnsAsync(2);

        var result = await sut.GetListAsync(new RoleQueryDTO { Page = 1, PageSize = 10 });

        Assert.True(result.Success);
        Assert.Equal(2, result.Data!.Count);
        Assert.NotNull(result.MetaData);
        Assert.Equal(2, result.MetaData!.Total);
        Assert.Equal(1, result.MetaData.Page);
        Assert.Equal(10, result.MetaData.PageSize);
    }
}
