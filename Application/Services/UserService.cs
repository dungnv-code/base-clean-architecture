#nullable disable

using System.Text.Json;
using Application.Constants;
using Application.DTOs.Common;
using Application.DTOs.EForm;
using Application.DTOs.RefreshToken;
using Application.DTOs.User;
using Application.Helpers;
using Application.IRepositories;
using Application.IServices;
using Application.Settings;
using Domain.Entities;
using Microsoft.Extensions.Options;
namespace Application.Services;

public class UserService : IUserService
{
    private readonly IUserRepository _repo;
    private readonly IUserRoleRepository _userRoleRepo;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IAuthSessionRepository _authSessionRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IRepository<UserRole> _userRoleRepository;
    private readonly JwtSettings _jwtSettings;
    public UserService(IUserRepository repo, IUserRoleRepository userRoleRepo, IJwtTokenService jwtTokenService, IAuthSessionRepository authSessionRepository, IRefreshTokenRepository refreshTokenRepository, IRepository<UserRole> userRoleRepository, IOptions<JwtSettings> jwtSettings)
    {
        _repo = repo;
        _userRoleRepo = userRoleRepo;
        _jwtTokenService = jwtTokenService;
        _authSessionRepository = authSessionRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _userRoleRepository = userRoleRepository;
        _jwtSettings = jwtSettings.Value;
    }

    public async Task<TResponse<List<UserResponseDTO>>> GetListAsync(UserQueryDTO query)
    {
        try
        {
            var result = await _repo.GetListAsync(query);
            return TResponse<List<UserResponseDTO>>.SuccessResponse(
                result.Items.Select(Map).ToList(),
                metaData: new MetaDataDTO { Page = query.Page, PageSize = query.PageSize, Total = result.Total });
        }
        catch { return TResponse<List<UserResponseDTO>>.FailResponse(CommonMessage.INTERNAL_SERVER_ERROR, 500); }
    }

    public async Task<TResponse<UserResponseDTO>> GetByIdAsync(Guid id)
    {
        var entity = await _repo.GetByIdAsync(id);
        Console.WriteLine("Entity:");
        Console.WriteLine(JsonSerializer.Serialize(entity, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
        return entity == null
            ? TResponse<UserResponseDTO>.FailResponse(UserMessage.NOT_FOUND, 404)
            : TResponse<UserResponseDTO>.SuccessResponse(Map(entity));
    }

    public async Task<TResponse<UserResponseDTO>> CreateAsync(UserRequestDTO request)
    {
        var error = Validate(request);
        var pwHash = HashPass.HashPassword(request.Password.Trim());
        if (error != null) return TResponse<UserResponseDTO>.FailResponse(error);
        try
        {
            var entity = new User { Name = request.Name.Trim(), Email = request.Email.Trim(), PhoneNumber = request.PhoneNumber.Trim(), Address = request.Address.Trim(), Avatar = request.Avatar.Trim(), Password = pwHash.Trim() };
            var userRole = new UserRole { UserId = entity.Id, RoleId = Guid.Parse(request.IdRole) };
            var newUser = await _repo.CreateAsync(entity);
            await _userRoleRepository.CreateAsync(userRole);
            return TResponse<UserResponseDTO>.SuccessResponse(Map(newUser));
        }
        catch { return TResponse<UserResponseDTO>.FailResponse(CommonMessage.INTERNAL_SERVER_ERROR, 500); }
    }

    public async Task<TResponse<UserResponseDTO>> UpdateAsync(Guid id, UserUpdateRequestDTO request)
    {
        var error = Validate(request);
        if (error != null) return TResponse<UserResponseDTO>.FailResponse(error);
        var entity = await _repo.GetByIdAsync(id);
        if (entity == null) return TResponse<UserResponseDTO>.FailResponse(UserMessage.NOT_FOUND, 404);
        try
        {
            entity.Name = request.Name.Trim();
            entity.Email = request.Email.Trim();
            entity.PhoneNumber = request.PhoneNumber.Trim();
            entity.Address = request.Address.Trim();
            entity.Avatar = request.Avatar.Trim();
            return TResponse<UserResponseDTO>.SuccessResponse(Map(await _repo.UpdateAsync(entity)));
        }
        catch { return TResponse<UserResponseDTO>.FailResponse(CommonMessage.INTERNAL_SERVER_ERROR, 500); }
    }

    public async Task<TResponse<bool>> DeleteAsync(Guid id)
    {
        var ok = await _repo.DeleteAsync(id);
        return ok ? TResponse<bool>.SuccessResponse(true) : TResponse<bool>.FailResponse(UserMessage.NOT_FOUND, 404);
    }

    public async Task<TResponse<UserLoginReponseDTO>> LoginAsync(UserLoginDTO request, String userAgent, string ipAddress)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return TResponse<UserLoginReponseDTO>.FailResponse(UserMessage.NOT_FOUND, 400);
        }

        if (string.IsNullOrWhiteSpace(request.Password))
        {
            return TResponse<UserLoginReponseDTO>.FailResponse("Thiếu mật khẩu!", 400);
        }

        var User = await _repo.GetByEmailAsync(request.Email);
        if (User == null || User.IsDeleted) return TResponse<UserLoginReponseDTO>.FailResponse(UserMessage.NOT_FOUND, 401);

        if (!HashPass.VerifyPassword(User.Password, request.Password))
        {
            return TResponse<UserLoginReponseDTO>.FailResponse(UserMessage.NOT_PASS, 401);
        }
        var roles = await _userRoleRepo.GetRolesByUserIdAsync(User.Id);

        var generatedRefreshToken = _jwtTokenService.GenerateRefreshToken();
        var now = DateTime.UtcNow;
        var deviceId = string.IsNullOrWhiteSpace(request.DeviceId) ? null : request.DeviceId.Trim();
        var deviceName = DeviceInfoHelper.GetDeviceName(userAgent);
        var session = await _authSessionRepository.GetByUserAndDeviceAsync(User.Id, deviceId);
        if (session == null)
        {
            session = new AuthSession
            {
                UserId = User.Id,
                TenantId = User.TenantId,
                DeviceId = deviceId,
                DeviceName = deviceName,
                UserAgent = userAgent,
                IpAddress = ipAddress ?? string.Empty,
                LastUsedAt = now,
                TokenVersion = 0,
                ExpiresAt = generatedRefreshToken.ExpiresAt,
                AbsoluteExpiresAt = now.AddDays(_jwtSettings.AbsoluteSessionExpirationDays),
            };
            await _authSessionRepository.CreateAsync(session);
        }
        else
        {
            session.DeviceName = deviceName;
            session.UserAgent = userAgent;
            session.IpAddress = ipAddress ?? string.Empty;
            session.LastUsedAt = now;
            session.TokenVersion = 0;
            session.ExpiresAt = generatedRefreshToken.ExpiresAt;
            await _authSessionRepository.UpdateAsync(session);
        }
        var accessToken = _jwtTokenService.GenerateAccessToken(User, roles.Select(r => r.Code), session.TokenVersion);
        var activeTokens = await _refreshTokenRepository.GetListAsync(
            x => x.SessionId == session.Id && x.UsedAt == null && x.RevokedAt == null);
        foreach (var activeToken in activeTokens)
        {
            activeToken.RevokedAt = now;
            activeToken.RevokedReason = "Replaced by new login";
            await _refreshTokenRepository.UpdateAsync(activeToken);
        }

        var refreshToken = new RefreshToken
        {
            SessionId = session.Id,
            TokenHash = generatedRefreshToken.TokenHash,
            FamilyId = Guid.NewGuid(),
            ExpiresAt = generatedRefreshToken.ExpiresAt
        };
        await _refreshTokenRepository.CreateAsync(refreshToken);

        return TResponse<UserLoginReponseDTO>.SuccessResponse(new UserLoginReponseDTO
        {
            AccessToken = accessToken,
            RefreshToken = generatedRefreshToken.RawToken
        });
    }

    public async Task<TResponse<bool>> LogoutAsync(string userId, string deviceId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return TResponse<bool>.FailResponse("Thiếu thông tin người dùng!", 400);
        }

        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return TResponse<bool>.FailResponse("Thiếu deviceId!", 400);
        }

        if (!Guid.TryParse(userId, out var userGuid))
        {
            return TResponse<bool>.FailResponse("Thông tin người dùng không hợp lệ!", 401);
        }

        var existingSession = await _authSessionRepository.GetByUserAndDeviceAsync(userGuid, deviceId);
        if (existingSession == null)
        {
            return TResponse<bool>.FailResponse("Phiên đăng nhập không tồn tại!", 404);
        }

        var now = DateTime.UtcNow;
        existingSession.Status = AuthSessionStatus.Revoked;
        existingSession.RevokedAt = now;
        existingSession.RevokedReason = "User logged out";
        existingSession.TokenVersion += 1;
        await _authSessionRepository.UpdateAsync(existingSession);

        var activeTokens = await _refreshTokenRepository.GetListAsync(
            x => x.SessionId == existingSession.Id && x.UsedAt == null && x.RevokedAt == null);
        foreach (var activeToken in activeTokens)
        {
            activeToken.RevokedAt = now;
            activeToken.RevokedReason = "User logged out";
            await _refreshTokenRepository.UpdateAsync(activeToken);
        }

        return TResponse<bool>.SuccessResponse(true);
    }

    public async Task<TResponse<RefreshTokenResponseDTO>> RefreshTokenAsync(RefreshTokenRequestDTO request, string userAgent, string ipAddress, int AuTokenVersion)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Thiếu refresh token!", 401);
        }
        var Tokenhash = _jwtTokenService.ComputeSha256Hash(request.Token);
        var refreshtoken = await _refreshTokenRepository.GetRefreshTokenHashAsync(Tokenhash);
        if (refreshtoken == null || refreshtoken.RevokedAt != null || refreshtoken.ExpiresAt <= DateTime.UtcNow)
        {
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Refresh token không hợp lệ!", 401);
        }

        var session = await _authSessionRepository.GetByIdAsync(refreshtoken.SessionId);
        if (session == null || session.Status != AuthSessionStatus.Active || session.RevokedAt != null || session.ExpiresAt <= DateTime.UtcNow || session.AbsoluteExpiresAt <= DateTime.UtcNow)
        {
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Phiên làm việc không hợp lệ!", 401);
        }
        if (session.TokenVersion != AuTokenVersion)
        {
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Accesstoken token đã được sử dụng!", 401);
        }
        if (refreshtoken.UsedAt != null)
        {
            var now = DateTime.UtcNow;
            session.Status = AuthSessionStatus.Revoked;
            session.RevokedAt = now;
            session.RevokedReason = "Refresh token reuse detected";
            session.TokenVersion += 1;
            await _authSessionRepository.UpdateAsync(session);
            var activeTokens = await _refreshTokenRepository.GetListAsync(
                x => x.SessionId == session.Id && x.UsedAt == null && x.RevokedAt == null);
            foreach (var activeToken in activeTokens)
            {
                activeToken.RevokedAt = now;
                activeToken.RevokedReason = "Refresh token reuse detected";
                await _refreshTokenRepository.UpdateAsync(activeToken);
            }
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Refresh token đã được sử dụng!", 401);
        }
        var user = await _repo.GetByIdAsync(session.UserId);
        if (user == null || user.IsDeleted)
        {
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Người dùng không tồn tại!", 400);
        }

        var newRefreshToken = _jwtTokenService.GenerateRefreshToken();
        var newAccessToken = _jwtTokenService.GenerateAccessToken(await _repo.GetByIdAsync(session.UserId), (await _userRoleRepo.GetRolesByUserIdAsync(session.UserId)).Select(r => r.Code), session.TokenVersion);
        var newRefreshTokenEntity = new RefreshToken
        {
            SessionId = session.Id,
            TokenHash = newRefreshToken.TokenHash,
            FamilyId = refreshtoken.FamilyId,
            ExpiresAt = newRefreshToken.ExpiresAt
        };
        await _refreshTokenRepository.CreateAsync(newRefreshTokenEntity);
        // Mark the old refresh token as used
        refreshtoken.UsedAt = DateTime.UtcNow;
        refreshtoken.ReplacedById = newRefreshTokenEntity.Id;
        await _refreshTokenRepository.UpdateAsync(refreshtoken);
        // Update the session's last used time and expiration
        session.LastUsedAt = DateTime.UtcNow;
        session.ExpiresAt = newRefreshToken.ExpiresAt;
        session.UserAgent = userAgent;
        session.IpAddress = ipAddress ?? string.Empty;
        await _authSessionRepository.UpdateAsync(session);
        // Return the new tokens to the client
        return TResponse<RefreshTokenResponseDTO>.SuccessResponse(new RefreshTokenResponseDTO
        {
            AccessToken = newAccessToken,
            RefreshToken = newRefreshToken.RawToken,
            ExpiresAt = newRefreshToken.ExpiresAt
        });
    }

    private static string Validate(UserBaseDTO r)
    {
        var fields = new (string Value, string Message)[]
        {
            (r.Name, UserMessage.NAME_REQUIRED),
            (r.Email, UserMessage.EMAIL_REQUIRED),
            (r.PhoneNumber, UserMessage.PHONE_NUMBER_REQUIRED),
            (r.Address, UserMessage.ADDRESS_REQUIRED),
            (r.Avatar, UserMessage.AVATAR_REQUIRED),
        };
        foreach (var (value, message) in fields)
            if (string.IsNullOrWhiteSpace(value)) return message;
        return null;
    }

    private static UserResponseDTO Map(User e) => new()
    { Id = e.Id, Name = e.Name, Email = e.Email, PhoneNumber = e.PhoneNumber, Address = e.Address, Avatar = e.Avatar, CreatedAt = e.CreatedAt, UpdatedAt = e.UpdatedAt };

}
