#nullable disable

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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Application.DTOs.Session;
using Application.Common;
using Application.Common.CacheKeys;
namespace Application.Services;

public class UserService : IUserService
{
    private readonly IUserRepository _repo;
    private readonly IUserRoleRepository _userRoleRepo;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IAuthSessionRepository _authSessionRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IRepository<UserRole> _userRoleRepository;
    private readonly IRepository<Role> _roleRepository;
    private readonly JwtSettings _jwtSettings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IEmailRepository _emailService;
    private readonly ILogger<UserService> _logger;
    private readonly IRedisService _redis;

    public UserService(IUserRepository repo, IUserRoleRepository userRoleRepo, IRepository<Role> roleRepository, IJwtTokenService jwtTokenService, IAuthSessionRepository authSessionRepository, IRefreshTokenRepository refreshTokenRepository, IRepository<UserRole> userRoleRepository, IOptions<JwtSettings> jwtSettings, IUnitOfWork unitOfWork, IEmailRepository emailRepository, ILogger<UserService> logger, IRedisService redis)
    {
        _repo = repo;
        _userRoleRepo = userRoleRepo;
        _jwtTokenService = jwtTokenService;
        _authSessionRepository = authSessionRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
        _jwtSettings = jwtSettings.Value;
        _unitOfWork = unitOfWork;
        _emailService = emailRepository;
        _logger = logger;
        _redis = redis;

    }

    public async Task<TResponse<List<UserResponseDTO>>> GetListAsync(UserQueryDTO query)
    {
        var ver = long.TryParse(await _redis.GetAsync(CacheKeys.UserListVersion), out var v) ? v : 0;
        var queryHash = QueryHash.Create(query);
        var key = CacheKeys.UserList(ver, queryHash);
        var cached = await _redis.GetJsonAsync<PagedResultCache<UserResponseDTO>>(key);
        if (cached is not null)
        {
            return TResponse<List<UserResponseDTO>>.SuccessResponse(cached.Items, metaData: new MetaDataDTO { Page = cached.Page, PageSize = cached.PageSize, Total = cached.Total });
        }
        try
        {
            var result = await _repo.GetListAsync(query);
            var data = new PagedResultCache<UserResponseDTO> { Items = result.Items.Select(Map).ToList(), Page = query.Page, PageSize = query.PageSize, Total = result.Total };
            await _redis.SetJsonAsync(key, data, TimeSpan.FromSeconds(60));
            return TResponse<List<UserResponseDTO>>.SuccessResponse(
                data.Items,
                metaData: new MetaDataDTO { Page = query.Page, PageSize = query.PageSize, Total = data.Total });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lấy danh sách người dùng thất bại");
            return TResponse<List<UserResponseDTO>>.FailResponse(CommonMessage.INTERNAL_SERVER_ERROR, 500);
        }
    }

    public async Task<TResponse<UserResponseDTO>> GetByIdAsync(Guid id)
    {
        var dto = await _redis.GetOrSetAsync(
            CacheKeys.User(id),
            async () =>
            {
                var e = await _repo.GetByIdAsNoTrackingAsync(id);
                return e is null ? null : Map(e);
            },
            TimeSpan.FromMinutes(10)
        );

        return dto is null ? TResponse<UserResponseDTO>.FailResponse(UserMessage.NOT_FOUND, 404)
        : TResponse<UserResponseDTO>.SuccessResponse(dto);
    }

    public async Task<TResponse<UserResponseDTO>> CreateAsync(UserRequestDTO request)
    {
        var error = Validate(request);
        if (!string.IsNullOrWhiteSpace(request.Password))
        {
            if (request.Password.Length < 6)
            {
                return TResponse<UserResponseDTO>.FailResponse("Mật khẩu phải có ít nhất 6 ký tự!", 400);
            }
        }
        else
        {
            return TResponse<UserResponseDTO>.FailResponse("Thiếu mật khẩu!", 400);
        }
        var pwHash = HashPass.HashPassword(request.Password.Trim());
        if (error != null) return TResponse<UserResponseDTO>.FailResponse(error);

        if (!Guid.TryParse(request.IdRole, out var roleId))
        {
            return TResponse<UserResponseDTO>.FailResponse("Mã vai trò không hợp lệ!", 400);
        }
        var exitsRoleUser = await _roleRepository.GetByIdAsNoTrackingAsync(roleId);
        if (exitsRoleUser == null)
        {
            return TResponse<UserResponseDTO>.FailResponse("Vai trò không tồn tại!", 404);
        }
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var entity = new User { Name = request.Name.Trim(), Email = request.Email.Trim(), PhoneNumber = request.PhoneNumber.Trim(), Address = request.Address.Trim(), Avatar = request.Avatar.Trim(), Password = pwHash.Trim() };
            var userRole = new UserRole { UserId = entity.Id, RoleId = roleId };
            var newUser = await _repo.CreateAsync(entity);
            await _userRoleRepository.CreateAsync(userRole);
            await _unitOfWork.CommitAsync();
            await _redis.IncrementAsync(CacheKeys.UserListVersion);
            return TResponse<UserResponseDTO>.SuccessResponse(Map(newUser));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tạo người dùng thất bại, email: {Email}", request.Email);
            await _unitOfWork.RollbackAsync();
            return TResponse<UserResponseDTO>.FailResponse(CommonMessage.INTERNAL_SERVER_ERROR, 500);
        }
    }

    public async Task<TResponse<UserResponseDTO>> UpdateAsync(Guid id, UserUpdateRequestDTO request)
    {
        var error = Validate(request);
        if (error != null) return TResponse<UserResponseDTO>.FailResponse(error);
        var entity = await _repo.GetByIdAsync(id);
        if (entity == null) return TResponse<UserResponseDTO>.FailResponse(UserMessage.NOT_FOUND, 404);
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            entity.Name = request.Name.Trim();
            entity.Email = request.Email.Trim();
            entity.PhoneNumber = request.PhoneNumber.Trim();
            entity.Address = request.Address.Trim();
            entity.Avatar = request.Avatar.Trim();
            var userDTO = Map(await _repo.UpdateAsync(entity));
            await _unitOfWork.CommitAsync();
            await _redis.DeleteAsync(CacheKeys.User(userDTO.Id));
            await _redis.IncrementAsync(CacheKeys.UserListVersion);
            return TResponse<UserResponseDTO>.SuccessResponse(userDTO);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cập nhật người dùng thất bại, id: {UserId}", id);
            await _unitOfWork.RollbackAsync();
            return TResponse<UserResponseDTO>.FailResponse(CommonMessage.INTERNAL_SERVER_ERROR, 500);
        }
    }

    public async Task<TResponse<bool>> DeleteAsync(Guid id)
    {
        var ok = await _repo.DeleteAsync(id);
        if (ok)
        {
            await _redis.DeleteAsync(CacheKeys.User(id));
            await _redis.IncrementAsync(CacheKeys.UserListVersion);
        }
        return ok ? TResponse<bool>.SuccessResponse(true) : TResponse<bool>.FailResponse(UserMessage.NOT_FOUND, 404);
    }

    public async Task<TResponse<UserLoginReponseDTO>> LoginAsync(UserLoginDTO request, String userAgent, string ipAddress)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return TResponse<UserLoginReponseDTO>.FailResponse(UserMessage.NOT_FOUND, 401);
        }

        if (string.IsNullOrWhiteSpace(request.Password))
        {
            return TResponse<UserLoginReponseDTO>.FailResponse("Thiếu mật khẩu!", 401);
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
            session.TokenVersion += 1;
            session.ExpiresAt = generatedRefreshToken.ExpiresAt;
            await _authSessionRepository.UpdateAsync(session);
        }
        var accessToken = _jwtTokenService.GenerateAccessToken(User, roles.Select(r => r.Code), session.TokenVersion, session.Id);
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

    public async Task<TResponse<bool>> LogoutAsync(string SessionId)
    {
        if (string.IsNullOrWhiteSpace(SessionId))
        {
            return TResponse<bool>.FailResponse("Thiếu thông tin phiên đăng nhập!", 400);
        }

        if (!Guid.TryParse(SessionId, out var sessionId))
        {
            return TResponse<bool>
                .FailResponse("Thông tin phiên đăng nhập không hợp lệ!", 401);
        }

        var existingSession = await _authSessionRepository.GetByIdAsync(sessionId);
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

    public async Task<TResponse<RefreshTokenResponseDTO>> RefreshTokenAsync(
     RefreshTokenRequestDTO request, string userAgent, string ipAddress)
    {

        if (string.IsNullOrWhiteSpace(request.Token))
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Thiếu refresh token!", 401);

        var tokenHash = _jwtTokenService.ComputeSha256Hash(request.Token);
        var refreshtoken = await _refreshTokenRepository.GetRefreshTokenHashAsync(tokenHash);
        if (refreshtoken == null || refreshtoken.RevokedAt != null || refreshtoken.ExpiresAt <= DateTime.UtcNow)
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Refresh token không hợp lệ!", 401);

        var session = await _authSessionRepository.GetByIdAsync(refreshtoken.SessionId);
        if (session == null || session.Status != AuthSessionStatus.Active || session.RevokedAt != null
            || session.ExpiresAt <= DateTime.UtcNow || session.AbsoluteExpiresAt <= DateTime.UtcNow)
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Phiên làm việc không hợp lệ!", 401);

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var now = DateTime.UtcNow;
            var affectedRows =
            await _refreshTokenRepository.TryMarkAsUsedAsync(refreshtoken.Id, now);
            if (affectedRows != 1)
            {
                var currentRefreshToken = await _refreshTokenRepository.GetByIdAsNoTrackingAsync(refreshtoken.Id);
                if (currentRefreshToken?.UsedAt != null)
                {
                    session.Status = AuthSessionStatus.Revoked;
                    session.RevokedAt = now;
                    session.RevokedReason = "Refresh token reuse detected";

                    await _authSessionRepository.UpdateAsync(session);

                    var activeTokens = await _refreshTokenRepository.GetListAsync(
                        x => x.SessionId == session.Id
                             && x.UsedAt == null
                             && x.RevokedAt == null);

                    foreach (var activeToken in activeTokens)
                    {
                        activeToken.RevokedAt = now;
                        activeToken.RevokedReason = "Refresh token reuse detected";

                        await _refreshTokenRepository.UpdateAsync(activeToken);
                    }

                    await _unitOfWork.CommitAsync();

                    return TResponse<RefreshTokenResponseDTO>
                        .FailResponse(
                            "Phát hiện refresh token reuse. Phiên đăng nhập đã bị thu hồi!",
                            401);
                }

                await _unitOfWork.RollbackAsync();
                return TResponse<RefreshTokenResponseDTO>
               .FailResponse("Refresh token không hợp lệ hoặc đã được sử dụng!", 401);
            }

            var user = await _repo.GetByIdAsync(session.UserId);
            if (user == null || user.IsDeleted)
            {
                await _unitOfWork.RollbackAsync();
                return TResponse<RefreshTokenResponseDTO>.FailResponse("Người dùng không tồn tại!", 400);
            }

            var newRefreshToken = _jwtTokenService.GenerateRefreshToken();

            session.LastUsedAt = DateTime.UtcNow;
            session.ExpiresAt = newRefreshToken.ExpiresAt;
            session.UserAgent = userAgent;
            session.IpAddress = ipAddress ?? string.Empty;
            await _authSessionRepository.UpdateAsync(session);

            var roles = (await _userRoleRepo.GetRolesByUserIdAsync(session.UserId)).Select(r => r.Code);
            var newAccessToken = _jwtTokenService.GenerateAccessToken(user, roles, session.TokenVersion, session.Id);

            var newRefreshTokenEntity = new RefreshToken
            {
                SessionId = session.Id,
                TokenHash = newRefreshToken.TokenHash,
                FamilyId = refreshtoken.FamilyId,
                ExpiresAt = newRefreshToken.ExpiresAt
            };
            await _refreshTokenRepository.CreateAsync(newRefreshTokenEntity);

            refreshtoken.UsedAt = DateTime.UtcNow;
            refreshtoken.ReplacedById = newRefreshTokenEntity.Id;
            await _refreshTokenRepository.UpdateAsync(refreshtoken);

            await _unitOfWork.CommitAsync();

            return TResponse<RefreshTokenResponseDTO>.SuccessResponse(new RefreshTokenResponseDTO
            {
                AccessToken = newAccessToken,
                RefreshToken = newRefreshToken.RawToken,
                ExpiresAt = newRefreshToken.ExpiresAt
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Làm mới refresh token thất bại, sessionId: {SessionId}", session.Id);
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<TResponse<bool>> LogoutAllSessionAsync()
    {
        var now = DateTime.UtcNow;

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var row = await _authSessionRepository.RevokeActiveSessionsAsync(now);
            if (row == 0)
            {
                await _unitOfWork.RollbackAsync();
                return TResponse<bool>.FailResponse("Không có phiên đăng nhập nào để thu hồi!", 404);
            }
            await _refreshTokenRepository.RevokeActiveRefreshTokensBySessionIdsAsync(now);
            await _unitOfWork.CommitAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Thu hồi toàn bộ phiên đăng nhập thất bại");
            await _unitOfWork.RollbackAsync();
            throw;
        }
        return TResponse<bool>.SuccessResponse(true);
    }

    public async Task<TResponse<List<SessionResponseDTO>>> GetMySessionsAsync(string userIdRaw)
    {
        if (!Guid.TryParse(userIdRaw, out var userId))
        {
            return TResponse<List<SessionResponseDTO>>.FailResponse("Mã người dùng không hợp lệ!", 400);
        }
        var sessions = await _authSessionRepository.GetListAsync(x => x.UserId == userId);
        var sessionDtos = sessions.Select(s => new SessionResponseDTO
        {
            Id = s.Id,
            DeviceName = s.DeviceName,
            UserAgent = s.UserAgent,
            IpAddress = s.IpAddress,
            Status = s.Status.ToString(),
            CreatedAt = s.CreatedAt,
            ExpiresAt = s.ExpiresAt
        }).ToList();
        return TResponse<List<SessionResponseDTO>>.SuccessResponse(sessionDtos);
    }

    public async Task<TResponse<List<SessionResponseDTO>>> GetAllSessionsAsync()
    {
        var sessions = await _authSessionRepository.GetListAsync(x => true);
        var sessionDtos = sessions.Select(s => new SessionResponseDTO
        {
            Id = s.Id,
            DeviceName = s.DeviceName,
            UserAgent = s.UserAgent,
            IpAddress = s.IpAddress,
            ExpiresAt = s.ExpiresAt,
            Status = s.Status.ToString(),
            CreatedAt = s.CreatedAt,
        }).ToList();

        return TResponse<List<SessionResponseDTO>>.SuccessResponse(sessionDtos);
    }

    public async Task TestSendEmailAsync(string emailTo)
    {
        var subject = "Test Email";
        var htmlBody = "<h1>This is a test email</h1><p>Sent from the Base API.</p>";
        await _emailService.SendAsync(emailTo, subject, htmlBody);
    }

    public async Task<TResponse<bool>> RevokeSessionAsync(Guid IdSession, string IdUser)
    {
        if (IdSession == Guid.Empty)
        {
            return TResponse<bool>.FailResponse("Thiếu thông tin phiên đăng nhập!", 400);
        }
        var session = await _authSessionRepository.GetByIdAsync(IdSession);
        if (session == null)
        {
            return TResponse<bool>.FailResponse("Phiên đăng nhập không tồn tại!", 404);
        }

        if (session.Status == AuthSessionStatus.Revoked)
        {
            return TResponse<bool>.FailResponse("Phiên đăng nhập đã bị thu hồi!", 400);
        }

        if (session.UserId != Guid.Parse(IdUser))
        {
            return TResponse<bool>.FailResponse("Không thể thu hồi phiên đăng nhập của người dùng khác!", 400);
        }

        var now = DateTime.UtcNow;
        session.Status = AuthSessionStatus.Revoked;
        session.RevokedAt = now;
        session.RevokedReason = "Revoked by user";
        session.TokenVersion += 1;
        await _authSessionRepository.UpdateAsync(session);

        var activeTokens = await _refreshTokenRepository.GetListAsync(
            x => x.SessionId == session.Id && x.UsedAt == null && x.RevokedAt == null);
        foreach (var activeToken in activeTokens)
        {
            activeToken.RevokedAt = now;
            activeToken.RevokedReason = "Revoked by user";
            await _refreshTokenRepository.UpdateAsync(activeToken);
        }

        return TResponse<bool>.SuccessResponse(true);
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
