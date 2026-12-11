using System.Linq.Expressions;
using Application.Common;
using Application.Common.CacheKeys;
using Application.DTOs.RefreshToken;
using Application.DTOs.Role;
using Application.DTOs.User;
using Application.Helpers;
using Application.IRepositories;
using Application.IServices;
using Application.Services;
using Application.Settings;
using Basebe.Tests.Fakes;
using Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace Basebe.Tests.Services;

public class UserServiceTests
{
    private sealed class Harness
    {
        public Mock<IUserRepository> Repo { get; } = new();
        public Mock<IUserRoleRepository> UserRoleRepo { get; } = new();
        public Mock<IRepository<Role>> RoleRepo { get; } = new();
        public Mock<IJwtTokenService> Jwt { get; } = new();
        public Mock<IAuthSessionRepository> SessionRepo { get; } = new();
        public Mock<IRefreshTokenRepository> RefreshRepo { get; } = new();
        public Mock<IRepository<UserRole>> UserRoleGeneric { get; } = new();
        public Mock<IUnitOfWork> UnitOfWork { get; } = new();
        public Mock<IEmailRepository> Email { get; } = new();
        public Mock<ILogger<UserService>> Logger { get; } = new();
        public FakeRedisService Redis { get; } = new();
        public JwtSettings Settings { get; } = new()
        {
            Secret = "unit-test-secret-key-that-is-long-enough-0123456789",
            Issuer = "test-issuer",
            Audience = "test-audience"
        };

        public Harness()
        {
            UnitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            UnitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            UnitOfWork.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        public UserService Build() => new(
            Repo.Object,
            UserRoleRepo.Object,
            RoleRepo.Object,
            Jwt.Object,
            SessionRepo.Object,
            RefreshRepo.Object,
            UserRoleGeneric.Object,
            Options.Create(Settings),
            UnitOfWork.Object,
            Email.Object,
            Logger.Object,
            Redis);
    }

    private static UserRequestDTO ValidCreate(string roleId) => new()
    {
        Name = "Nguyen Van A",
        Email = "a@example.com",
        PhoneNumber = "0900000000",
        Address = "HCM",
        Avatar = "a.png",
        Password = "123456",
        IdRole = roleId
    };

    private static User MakeUser(string password = "123456") => new()
    {
        Id = Guid.NewGuid(),
        Name = "Nguyen Van A",
        Email = "a@example.com",
        Password = HashPass.HashPassword(password)
    };

    // ---------------- CreateAsync ----------------

    [Fact]
    public async Task CreateAsync_MissingPassword_ReturnsBadRequest()
    {
        var h = new Harness();
        var request = ValidCreate(Guid.NewGuid().ToString());
        request.Password = "";

        var result = await h.Build().CreateAsync(request);

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task CreateAsync_ShortPassword_ReturnsBadRequest()
    {
        var h = new Harness();
        var request = ValidCreate(Guid.NewGuid().ToString());
        request.Password = "123";

        var result = await h.Build().CreateAsync(request);

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task CreateAsync_MissingRequiredField_ReturnsBadRequest()
    {
        var h = new Harness();
        var request = ValidCreate(Guid.NewGuid().ToString());
        request.Name = "";

        var result = await h.Build().CreateAsync(request);

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task CreateAsync_InvalidRoleId_ReturnsBadRequest()
    {
        var h = new Harness();

        var result = await h.Build().CreateAsync(ValidCreate("not-a-guid"));

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task CreateAsync_RoleNotFound_ReturnsNotFound()
    {
        var h = new Harness();
        h.RoleRepo.Setup(r => r.GetByIdAsNoTrackingAsync(It.IsAny<Guid>())).ReturnsAsync((Role)null!);

        var result = await h.Build().CreateAsync(ValidCreate(Guid.NewGuid().ToString()));

        Assert.False(result.Success);
        Assert.Equal(404, result.Code);
    }

    [Fact]
    public async Task CreateAsync_Valid_CreatesUserAndCommits()
    {
        var h = new Harness();
        var roleId = Guid.NewGuid();
        h.RoleRepo.Setup(r => r.GetByIdAsNoTrackingAsync(roleId)).ReturnsAsync(new Role { Id = roleId });
        h.Repo.Setup(r => r.CreateAsync(It.IsAny<User>())).ReturnsAsync((User u) => u);
        h.UserRoleGeneric.Setup(r => r.CreateAsync(It.IsAny<UserRole>())).ReturnsAsync((UserRole ur) => ur);

        var result = await h.Build().CreateAsync(ValidCreate(roleId.ToString()));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        h.UnitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        h.UserRoleGeneric.Verify(r => r.CreateAsync(It.IsAny<UserRole>()), Times.Once);
    }

    // ---------------- GetByIdAsync ----------------

    [Fact]
    public async Task GetByIdAsync_Found_ReturnsSuccess()
    {
        var h = new Harness();
        var user = MakeUser();
        h.Repo.Setup(r => r.GetByIdAsNoTrackingAsync(user.Id)).ReturnsAsync(user);

        var result = await h.Build().GetByIdAsync(user.Id);

        Assert.True(result.Success);
        Assert.Equal(user.Id, result.Data!.Id);
    }

    [Fact]
    public async Task GetByIdAsync_NotFound_ReturnsNotFound()
    {
        var h = new Harness();
        h.Repo.Setup(r => r.GetByIdAsNoTrackingAsync(It.IsAny<Guid>())).ReturnsAsync((User)null!);

        var result = await h.Build().GetByIdAsync(Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(404, result.Code);
    }

    // ---------------- GetListAsync (cache) ----------------

    [Fact]
    public async Task GetListAsync_CacheHit_DoesNotHitRepository()
    {
        var h = new Harness();
        var query = new UserQueryDTO();
        var key = CacheKeys.UserList(0, QueryHash.Create(query));
        var cached = new PagedResultCache<UserResponseDTO>(
            new List<UserResponseDTO> { new() { Id = Guid.NewGuid(), Name = "Cached" } }, 1, 1, 10);
        await h.Redis.SetJsonAsync(key, cached);

        var result = await h.Build().GetListAsync(query);

        Assert.True(result.Success);
        Assert.Single(result.Data!);
        h.Repo.Verify(r => r.GetListAsync(It.IsAny<UserQueryDTO>()), Times.Never);
    }

    [Fact]
    public async Task GetListAsync_CacheMiss_QueriesRepository()
    {
        var h = new Harness();
        var query = new UserQueryDTO();
        var users = new List<User> { MakeUser() };
        h.Repo.Setup(r => r.GetListAsync(It.IsAny<UserQueryDTO>()))
            .ReturnsAsync(new PagedResult<User>(users, users.Count));

        var result = await h.Build().GetListAsync(query);

        Assert.True(result.Success);
        Assert.Single(result.Data!);
        h.Repo.Verify(r => r.GetListAsync(It.IsAny<UserQueryDTO>()), Times.Once);
    }

    // ---------------- DeleteAsync ----------------

    [Fact]
    public async Task DeleteAsync_Success_ReturnsTrue()
    {
        var h = new Harness();
        var id = Guid.NewGuid();
        h.Repo.Setup(r => r.DeleteAsync(id)).ReturnsAsync(true);

        var result = await h.Build().DeleteAsync(id);

        Assert.True(result.Success);
        Assert.True(result.Data);
    }

    [Fact]
    public async Task DeleteAsync_NotFound_ReturnsNotFound()
    {
        var h = new Harness();
        h.Repo.Setup(r => r.DeleteAsync(It.IsAny<Guid>())).ReturnsAsync(false);

        var result = await h.Build().DeleteAsync(Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(404, result.Code);
    }

    // ---------------- LoginAsync ----------------

    [Fact]
    public async Task LoginAsync_MissingEmail_ReturnsUnauthorized()
    {
        var h = new Harness();

        var result = await h.Build().LoginAsync(new UserLoginDTO { Email = "", Password = "x" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task LoginAsync_MissingPassword_ReturnsUnauthorized()
    {
        var h = new Harness();

        var result = await h.Build().LoginAsync(new UserLoginDTO { Email = "a@b.com", Password = "" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task LoginAsync_UserNotFound_ReturnsUnauthorized()
    {
        var h = new Harness();
        h.Repo.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync((User)null!);

        var result = await h.Build().LoginAsync(new UserLoginDTO { Email = "a@b.com", Password = "123456" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task LoginAsync_DeletedUser_ReturnsUnauthorized()
    {
        var h = new Harness();
        var user = MakeUser();
        user.IsDeleted = true;
        h.Repo.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync(user);

        var result = await h.Build().LoginAsync(new UserLoginDTO { Email = "a@b.com", Password = "123456" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ReturnsUnauthorized()
    {
        var h = new Harness();
        var user = MakeUser("correct-password");
        h.Repo.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync(user);

        var result = await h.Build().LoginAsync(new UserLoginDTO { Email = "a@b.com", Password = "wrong" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task LoginAsync_Valid_ReturnsTokens()
    {
        var h = new Harness();
        var user = MakeUser("123456");
        h.Repo.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync(user);
        h.UserRoleRepo.Setup(r => r.GetRolesByUserIdAsync(user.Id))
            .ReturnsAsync(new List<RoleDTO> { new() { Code = "Admin" } });
        h.Jwt.Setup(j => j.GenerateRefreshToken()).Returns(("raw-refresh", "hash", DateTime.UtcNow.AddDays(7)));
        h.Jwt.Setup(j => j.GenerateAccessToken(It.IsAny<User>(), It.IsAny<IEnumerable<string>>(), It.IsAny<int>(), It.IsAny<Guid>()))
            .Returns("access-token");
        h.SessionRepo.Setup(r => r.GetByUserAndDeviceAsync(user.Id, It.IsAny<string?>()))
            .ReturnsAsync((AuthSession?)null);
        h.SessionRepo.Setup(r => r.CreateAsync(It.IsAny<AuthSession>())).ReturnsAsync((AuthSession s) => s);
        h.RefreshRepo.Setup(r => r.GetListAsync(
                It.IsAny<Expression<Func<RefreshToken, bool>>>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<RefreshToken>());
        h.RefreshRepo.Setup(r => r.CreateAsync(It.IsAny<RefreshToken>())).ReturnsAsync((RefreshToken t) => t);

        var result = await h.Build().LoginAsync(
            new UserLoginDTO { Email = "a@b.com", Password = "123456", DeviceId = "dev-1" }, "ua", "ip");

        Assert.True(result.Success);
        Assert.Equal("access-token", result.Data!.AccessToken);
        Assert.Equal("raw-refresh", result.Data.RefreshToken);
    }

    // ---------------- LogoutAsync ----------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task LogoutAsync_MissingSessionId_ReturnsBadRequest(string sessionId)
    {
        var h = new Harness();

        var result = await h.Build().LogoutAsync(sessionId);

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task LogoutAsync_InvalidGuid_ReturnsUnauthorized()
    {
        var h = new Harness();

        var result = await h.Build().LogoutAsync("not-a-guid");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task LogoutAsync_SessionNotFound_ReturnsNotFound()
    {
        var h = new Harness();
        h.SessionRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((AuthSession)null!);

        var result = await h.Build().LogoutAsync(Guid.NewGuid().ToString());

        Assert.False(result.Success);
        Assert.Equal(404, result.Code);
    }

    [Fact]
    public async Task LogoutAsync_Valid_RevokesSession()
    {
        var h = new Harness();
        var session = new AuthSession { Id = Guid.NewGuid(), Status = AuthSessionStatus.Active };
        h.SessionRepo.Setup(r => r.GetByIdAsync(session.Id)).ReturnsAsync(session);
        h.SessionRepo.Setup(r => r.UpdateAsync(It.IsAny<AuthSession>())).ReturnsAsync((AuthSession s) => s);
        h.RefreshRepo.Setup(r => r.GetListAsync(
                It.IsAny<Expression<Func<RefreshToken, bool>>>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<RefreshToken>());

        var result = await h.Build().LogoutAsync(session.Id.ToString());

        Assert.True(result.Success);
        Assert.Equal(AuthSessionStatus.Revoked, session.Status);
    }

    // ---------------- Sessions ----------------

    [Fact]
    public async Task GetMySessionsAsync_InvalidUserId_ReturnsBadRequest()
    {
        var h = new Harness();

        var result = await h.Build().GetMySessionsAsync("bad");

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task GetMySessionsAsync_Valid_ReturnsMappedSessions()
    {
        var h = new Harness();
        var userId = Guid.NewGuid();
        h.SessionRepo.Setup(r => r.GetListAsync(
                It.IsAny<Expression<Func<AuthSession, bool>>>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<AuthSession> { new() { Id = Guid.NewGuid(), UserId = userId } });

        var result = await h.Build().GetMySessionsAsync(userId.ToString());

        Assert.True(result.Success);
        Assert.Single(result.Data!);
    }

    [Fact]
    public async Task GetAllSessionsAsync_ReturnsAllSessions()
    {
        var h = new Harness();
        h.SessionRepo.Setup(r => r.GetListAsync(
                It.IsAny<Expression<Func<AuthSession, bool>>>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<AuthSession> { new() { Id = Guid.NewGuid() }, new() { Id = Guid.NewGuid() } });

        var result = await h.Build().GetAllSessionsAsync();

        Assert.True(result.Success);
        Assert.Equal(2, result.Data!.Count);
    }

    // ---------------- RevokeSessionAsync ----------------

    [Fact]
    public async Task RevokeSessionAsync_EmptyId_ReturnsBadRequest()
    {
        var h = new Harness();

        var result = await h.Build().RevokeSessionAsync(Guid.Empty, Guid.NewGuid().ToString());

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task RevokeSessionAsync_SessionNotFound_ReturnsNotFound()
    {
        var h = new Harness();
        h.SessionRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((AuthSession)null!);

        var result = await h.Build().RevokeSessionAsync(Guid.NewGuid(), Guid.NewGuid().ToString());

        Assert.False(result.Success);
        Assert.Equal(404, result.Code);
    }

    [Fact]
    public async Task RevokeSessionAsync_AlreadyRevoked_ReturnsBadRequest()
    {
        var h = new Harness();
        var session = new AuthSession { Id = Guid.NewGuid(), Status = AuthSessionStatus.Revoked };
        h.SessionRepo.Setup(r => r.GetByIdAsync(session.Id)).ReturnsAsync(session);

        var result = await h.Build().RevokeSessionAsync(session.Id, session.UserId.ToString());

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task RevokeSessionAsync_OtherUser_ReturnsBadRequest()
    {
        var h = new Harness();
        var session = new AuthSession { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), Status = AuthSessionStatus.Active };
        h.SessionRepo.Setup(r => r.GetByIdAsync(session.Id)).ReturnsAsync(session);

        var result = await h.Build().RevokeSessionAsync(session.Id, Guid.NewGuid().ToString());

        Assert.False(result.Success);
        Assert.Equal(400, result.Code);
    }

    [Fact]
    public async Task RevokeSessionAsync_Valid_RevokesSession()
    {
        var h = new Harness();
        var session = new AuthSession { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), Status = AuthSessionStatus.Active };
        h.SessionRepo.Setup(r => r.GetByIdAsync(session.Id)).ReturnsAsync(session);
        h.SessionRepo.Setup(r => r.UpdateAsync(It.IsAny<AuthSession>())).ReturnsAsync((AuthSession s) => s);
        h.RefreshRepo.Setup(r => r.GetListAsync(
                It.IsAny<Expression<Func<RefreshToken, bool>>>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<RefreshToken>());

        var result = await h.Build().RevokeSessionAsync(session.Id, session.UserId.ToString());

        Assert.True(result.Success);
        Assert.Equal(AuthSessionStatus.Revoked, session.Status);
    }

    // ---------------- RefreshTokenAsync ----------------

    [Fact]
    public async Task RefreshTokenAsync_MissingToken_ReturnsUnauthorized()
    {
        var h = new Harness();

        var result = await h.Build().RefreshTokenAsync(new RefreshTokenRequestDTO { Token = "" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task RefreshTokenAsync_TokenNotFound_ReturnsUnauthorized()
    {
        var h = new Harness();
        h.Jwt.Setup(j => j.ComputeSha256Hash(It.IsAny<string>())).Returns("hash");
        h.RefreshRepo.Setup(r => r.GetRefreshTokenHashAsync("hash")).ReturnsAsync((RefreshToken)null!);

        var result = await h.Build().RefreshTokenAsync(new RefreshTokenRequestDTO { Token = "abc" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task RefreshTokenAsync_RevokedToken_ReturnsUnauthorized()
    {
        var h = new Harness();
        var token = new RefreshToken { Id = Guid.NewGuid(), RevokedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow.AddDays(1) };
        h.Jwt.Setup(j => j.ComputeSha256Hash(It.IsAny<string>())).Returns("hash");
        h.RefreshRepo.Setup(r => r.GetRefreshTokenHashAsync("hash")).ReturnsAsync(token);

        var result = await h.Build().RefreshTokenAsync(new RefreshTokenRequestDTO { Token = "abc" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    [Fact]
    public async Task RefreshTokenAsync_ExpiredToken_ReturnsUnauthorized()
    {
        var h = new Harness();
        var token = new RefreshToken { Id = Guid.NewGuid(), ExpiresAt = DateTime.UtcNow.AddDays(-1) };
        h.Jwt.Setup(j => j.ComputeSha256Hash(It.IsAny<string>())).Returns("hash");
        h.RefreshRepo.Setup(r => r.GetRefreshTokenHashAsync("hash")).ReturnsAsync(token);

        var result = await h.Build().RefreshTokenAsync(new RefreshTokenRequestDTO { Token = "abc" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
    }

    // ---------------- Email ----------------

    [Fact]
    public async Task TestSendEmailAsync_DelegatesToEmailService()
    {
        var h = new Harness();

        await h.Build().TestSendEmailAsync("a@b.com");

        h.Email.Verify(e => e.SendAsync("a@b.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RefreshTokenAsync_Valid_RotatesTokens()
    {
        var h = new Harness();
        var sessionId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var storedToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            FamilyId = Guid.NewGuid(),
            ExpiresAt = now.AddDays(1)
        };
        var session = new AuthSession
        {
            Id = sessionId,
            UserId = userId,
            Status = AuthSessionStatus.Active,
            ExpiresAt = now.AddDays(1),
            AbsoluteExpiresAt = now.AddDays(7)
        };
        var user = MakeUser();
        user.Id = userId;

        h.Jwt.Setup(j => j.ComputeSha256Hash(It.IsAny<string>())).Returns("hash");
        h.RefreshRepo.Setup(r => r.GetRefreshTokenHashAsync("hash")).ReturnsAsync(storedToken);
        h.SessionRepo.Setup(r => r.GetByIdAsync(sessionId)).ReturnsAsync(session);
        h.RefreshRepo.Setup(r => r.TryMarkAsUsedAsync(storedToken.Id, It.IsAny<DateTime>())).ReturnsAsync(1);
        h.Repo.Setup(r => r.GetByIdAsync(userId)).ReturnsAsync(user);
        h.Jwt.Setup(j => j.GenerateRefreshToken()).Returns(("new-raw", "new-hash", now.AddDays(7)));
        h.SessionRepo.Setup(r => r.UpdateAsync(It.IsAny<AuthSession>())).ReturnsAsync((AuthSession s) => s);
        h.UserRoleRepo.Setup(r => r.GetRolesByUserIdAsync(userId)).ReturnsAsync(new List<RoleDTO>());
        h.Jwt.Setup(j => j.GenerateAccessToken(It.IsAny<User>(), It.IsAny<IEnumerable<string>>(), It.IsAny<int>(), It.IsAny<Guid>())).Returns("new-access");
        h.RefreshRepo.Setup(r => r.CreateAsync(It.IsAny<RefreshToken>())).ReturnsAsync((RefreshToken t) => t);
        h.RefreshRepo.Setup(r => r.UpdateAsync(It.IsAny<RefreshToken>())).ReturnsAsync((RefreshToken t) => t);

        var result = await h.Build().RefreshTokenAsync(new RefreshTokenRequestDTO { Token = "abc" }, "ua", "ip");

        Assert.True(result.Success);
        Assert.Equal("new-access", result.Data!.AccessToken);
        Assert.Equal("new-raw", result.Data.RefreshToken);
        Assert.NotNull(storedToken.UsedAt);
    }

    [Fact]
    public async Task RefreshTokenAsync_ReuseDetected_RevokesSessionAndFails()
    {
        var h = new Harness();
        var sessionId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var storedToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            FamilyId = Guid.NewGuid(),
            ExpiresAt = now.AddDays(1)
        };
        var currentToken = new RefreshToken { Id = storedToken.Id, UsedAt = now.AddMinutes(-1) };
        var session = new AuthSession
        {
            Id = sessionId,
            UserId = userId,
            Status = AuthSessionStatus.Active,
            ExpiresAt = now.AddDays(1),
            AbsoluteExpiresAt = now.AddDays(7)
        };

        h.Jwt.Setup(j => j.ComputeSha256Hash(It.IsAny<string>())).Returns("hash");
        h.RefreshRepo.Setup(r => r.GetRefreshTokenHashAsync("hash")).ReturnsAsync(storedToken);
        h.SessionRepo.Setup(r => r.GetByIdAsync(sessionId)).ReturnsAsync(session);
        h.RefreshRepo.Setup(r => r.TryMarkAsUsedAsync(storedToken.Id, It.IsAny<DateTime>())).ReturnsAsync(0);
        h.RefreshRepo.Setup(r => r.GetByIdAsNoTrackingAsync(storedToken.Id)).ReturnsAsync(currentToken);
        h.SessionRepo.Setup(r => r.UpdateAsync(It.IsAny<AuthSession>())).ReturnsAsync((AuthSession s) => s);
        h.RefreshRepo.Setup(r => r.GetListAsync(
                It.IsAny<Expression<Func<RefreshToken, bool>>>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<RefreshToken> { new() { Id = Guid.NewGuid(), SessionId = sessionId } });
        h.RefreshRepo.Setup(r => r.UpdateAsync(It.IsAny<RefreshToken>())).ReturnsAsync((RefreshToken t) => t);

        var result = await h.Build().RefreshTokenAsync(new RefreshTokenRequestDTO { Token = "abc" }, "ua", "ip");

        Assert.False(result.Success);
        Assert.Equal(401, result.Code);
        Assert.Equal(AuthSessionStatus.Revoked, session.Status);
    }
}
