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
using Application.DTOs.Session;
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
    private readonly IUnitOfWork _unitOfWork;

    public UserService(IUserRepository repo, IUserRoleRepository userRoleRepo, IJwtTokenService jwtTokenService, IAuthSessionRepository authSessionRepository, IRefreshTokenRepository refreshTokenRepository, IRepository<UserRole> userRoleRepository, IOptions<JwtSettings> jwtSettings, IUnitOfWork unitOfWork)
    {
        _repo = repo;
        _userRoleRepo = userRoleRepo;
        _jwtTokenService = jwtTokenService;
        _authSessionRepository = authSessionRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _userRoleRepository = userRoleRepository;
        _jwtSettings = jwtSettings.Value;
        _unitOfWork = unitOfWork;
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

        if (!Guid.TryParse(request.IdRole, out var roleId))
        {
            return TResponse<UserResponseDTO>.FailResponse("Mã vai trò không hợp lệ!", 400);
        }

        try
        {
            var entity = new User { Name = request.Name.Trim(), Email = request.Email.Trim(), PhoneNumber = request.PhoneNumber.Trim(), Address = request.Address.Trim(), Avatar = request.Avatar.Trim(), Password = pwHash.Trim() };
            var userRole = new UserRole { UserId = entity.Id, RoleId = roleId };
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
        // ------------------------------------------------------------------
        // VÌ SAO PHẢI DÙNG TRANSACTION CHO REFRESH TOKEN (token rotation)
        // ------------------------------------------------------------------
        // Một lần refresh hợp lệ ghi vào 3 nơi:
        //   (1) AuthSession  : cập nhật LastUsedAt/ExpiresAt/UserAgent/IpAddress
        //   (2) RefreshToken : TẠO token mới
        //   (3) RefreshToken : đánh dấu token CŨ đã dùng + trỏ sang token mới
        // LƯU Ý: KHÔNG tăng TokenVersion ở đây. Refresh thường xảy ra khi access token
        // đã hết hạn, nên bump version không giết thêm token nào mà còn có thể gây 401
        // cho các request đang dùng token cũ. Việc thu hồi hàng loạt (bump/revoke session)
        // chỉ thực hiện ở logout, đăng nhập lại, đổi mật khẩu hoặc khi phát hiện reuse.
        // Nếu lưu rời rạc (mỗi bước một SaveChanges riêng) mà bước sau lỗi, dữ liệu
        // rơi vào trạng thái "nửa vời" (half-written):
        //   - Token mới đã tạo nhưng token cũ chưa bị vô hiệu => 2 token cùng sống.
        //   - Session đã cập nhật hạn dùng nhưng token mới chưa lưu => phiên và token lệch nhau.
        // => Toàn bộ các bước GHI phải nằm trong CÙNG một transaction: hoặc Commit
        //    tất cả, hoặc Rollback tất cả. Các bước ĐỌC thì không cần transaction.
        // ------------------------------------------------------------------

        if (string.IsNullOrWhiteSpace(request.Token))
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Thiếu refresh token!", 401);

        // ===== GIAI ĐOẠN 1: CHỈ ĐỌC - KHÔNG cần transaction =====
        // Chưa ghi gì nên mở transaction ở đây là thừa; kiểm tra hợp lệ trước để
        // tránh mở transaction cho những request chắc chắn bị từ chối.
        var tokenHash = _jwtTokenService.ComputeSha256Hash(request.Token);
        var refreshtoken = await _refreshTokenRepository.GetRefreshTokenHashAsync(tokenHash);
        if (refreshtoken == null || refreshtoken.RevokedAt != null || refreshtoken.ExpiresAt <= DateTime.UtcNow)
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Refresh token không hợp lệ!", 401);

        var session = await _authSessionRepository.GetByIdAsync(refreshtoken.SessionId);
        if (session == null || session.Status != AuthSessionStatus.Active || session.RevokedAt != null
            || session.ExpiresAt <= DateTime.UtcNow || session.AbsoluteExpiresAt <= DateTime.UtcNow)
            return TResponse<RefreshTokenResponseDTO>.FailResponse("Phiên làm việc không hợp lệ!", 401);

        // LƯU Ý VỀ ĐỒNG THỜI (race condition): các bước kiểm tra trên chạy TRƯỚC
        // transaction, nên 2 request dùng cùng một token có thể CÙNG vượt qua kiểm tra.
        // Transaction chỉ bảo đảm nguyên tử, KHÔNG tự chặn tranh chấp. Muốn chắc chắn
        // phải dùng optimistic concurrency (rowversion) hoặc câu UPDATE có điều kiện
        // "WHERE UsedAt IS NULL" rồi kiểm tra số dòng bị ảnh hưởng.

        // ===== GIAI ĐOẠN 2: MỞ TRANSACTION (từ đây bắt đầu ghi dữ liệu) =====
        // Các repository bên dưới đều gọi _context.SaveChangesAsync(). Khi đã mở
        // transaction, mỗi SaveChanges chỉ đẩy thay đổi vào transaction chứ CHƯA bền
        // vững; chỉ khi CommitAsync() thành công thì toàn bộ mới được ghi thật vào DB.
        // Đó là lý do UnitOfWork và các repository phải dùng CHUNG một AppDbContext
        // scoped (cùng một connection + transaction).
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // --- Nhánh 1: phát hiện DÙNG LẠI refresh token đã dùng ---
            // Đây là dấu hiệu token bị đánh cắp (kẻ tấn công dùng lại token cũ).
            // Phản ứng an toàn: thu hồi TOÀN BỘ session và các token còn sống của
            // session đó, KHÔNG cấp token mới.

            var now = DateTime.UtcNow;
            var affectedRows =
            await _refreshTokenRepository.TryMarkAsUsedAsync(refreshtoken.Id, now);
            if (affectedRows != 1)
            {
                // var currentToken = await _refreshTokenRepository.GetByIdAsync(refreshtoken.Id);
                if (refreshtoken?.UsedAt != null)
                {
                    // 1. Thu hồi session
                    session.Status = AuthSessionStatus.Revoked;
                    session.RevokedAt = now;
                    session.RevokedReason = "Refresh token reuse detected";

                    await _authSessionRepository.UpdateAsync(session);

                    // 2. Thu hồi các refresh token còn hiệu lực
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

                    // 3. Commit để lưu trạng thái thu hồi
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

            // PHẢI COMMIT (không phải Rollback) trước khi trả lỗi: việc thu hồi
            // session/token ở trên là kết quả nghiệp vụ ta MUỐN giữ lại dù request
            // trả 401. Nếu rollback, kẻ tấn công vẫn tiếp tục dùng được token cũ.
            // => Transaction bảo vệ tính nguyên tử của CẢ CỤM thao tác revoke,
            //    không đồng nghĩa với "gặp lỗi là rollback hết".

            // --- Nhánh 2: XOAY TOKEN (rotate) hợp lệ ---
            var user = await _repo.GetByIdAsync(session.UserId);
            if (user == null || user.IsDeleted)
            {
                // Tới đây chưa ghi gì trong transaction; rollback để đóng transaction
                // sạch sẽ (giải phóng connection) và không để transaction bị treo.
                await _unitOfWork.RollbackAsync();
                return TResponse<RefreshTokenResponseDTO>.FailResponse("Người dùng không tồn tại!", 400);
            }

            // Sinh cặp token mới. Refresh token mới giữ CÙNG FamilyId với token cũ để
            // còn truy vết được cả chuỗi xoay vòng (token family) khi phát hiện reuse.
            var newRefreshToken = _jwtTokenService.GenerateRefreshToken();

            // Bước 1/3: cập nhật AuthSession (hạn dùng + thông tin thiết bị; giữ nguyên TokenVersion).
            session.LastUsedAt = DateTime.UtcNow;
            session.ExpiresAt = newRefreshToken.ExpiresAt;
            session.UserAgent = userAgent;
            session.IpAddress = ipAddress ?? string.Empty;
            await _authSessionRepository.UpdateAsync(session);

            var roles = (await _userRoleRepo.GetRolesByUserIdAsync(session.UserId)).Select(r => r.Code);
            var newAccessToken = _jwtTokenService.GenerateAccessToken(user, roles, session.TokenVersion, session.Id);

            // Bước 2/3: tạo RefreshToken mới.
            var newRefreshTokenEntity = new RefreshToken
            {
                SessionId = session.Id,
                TokenHash = newRefreshToken.TokenHash,
                FamilyId = refreshtoken.FamilyId,
                ExpiresAt = newRefreshToken.ExpiresAt
            };
            await _refreshTokenRepository.CreateAsync(newRefreshTokenEntity);

            // Bước 3/3: đánh dấu token cũ đã dùng + trỏ sang token mới (phục vụ truy vết).
            refreshtoken.UsedAt = DateTime.UtcNow;
            refreshtoken.ReplacedById = newRefreshTokenEntity.Id;
            await _refreshTokenRepository.UpdateAsync(refreshtoken);

            // Commit: 3 bước trên trở thành MỘT khối nguyên tử. Chỉ tới đây token mới
            // thực sự được ghi và token cũ mới thực sự bị vô hiệu.
            await _unitOfWork.CommitAsync();

            return TResponse<RefreshTokenResponseDTO>.SuccessResponse(new RefreshTokenResponseDTO
            {
                AccessToken = newAccessToken,
                RefreshToken = newRefreshToken.RawToken,
                ExpiresAt = newRefreshToken.ExpiresAt
            });
        }
        catch
        {
            // Bất kỳ lỗi nào trong khối trên (DB, mạng, logic...) đều Rollback để
            // tránh trạng thái nửa vời. Sau đó `throw` để tầng trên (controller/
            // middleware) xử lý và trả lỗi thống nhất cho client.
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<TResponse<bool>> LogoutAllSessionAsync()
    {
        var now = DateTime.UtcNow;
        var activeSessions = await _authSessionRepository.GetListAsync(x => x.Status == AuthSessionStatus.Active
        && x.RevokedAt == null && x.ExpiresAt > now && x.AbsoluteExpiresAt > now);
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            foreach (var activeSessionItem in activeSessions)
            {
                activeSessionItem.Status = AuthSessionStatus.Revoked;
                activeSessionItem.RevokedAt = now;
                activeSessionItem.TokenVersion += 1;
                activeSessionItem.RevokedReason = "Admin revoked all sessions";
                await _authSessionRepository.UpdateAsync(activeSessionItem);
                var activeTokens = await _refreshTokenRepository.GetListAsync(
                    x => x.SessionId == activeSessionItem.Id && x.UsedAt == null && x.RevokedAt == null);
                foreach (var activeToken in activeTokens)
                {
                    activeToken.RevokedAt = now;
                    activeToken.RevokedReason = "Admin revoked all sessions";
                    await _refreshTokenRepository.UpdateAsync(activeToken);
                }
            }
            await _unitOfWork.CommitAsync();
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
        return TResponse<bool>.SuccessResponse(true);
    }

    public async Task<TResponse<List<SessionResponseDTO>>> GetMySessionsAsync(Guid Iduser)
    {
        if (!Guid.TryParse(Iduser.ToString(), out var userId))
        {
            return TResponse<List<SessionResponseDTO>>.FailResponse("Mã người dùng không hợp lệ!", 400);
        }
        var sessions = await _authSessionRepository.GetListAsync(x => x.UserId == Iduser);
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
