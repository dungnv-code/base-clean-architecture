using Application.Constants;
using Application.DTOs.EForm;
using Application.DTOs.RefreshToken;
using Application.DTOs.User;
using Application.IServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Api.Controllers;

/// <summary>Quản lý Người dùng</summary>
public class UserController : BaseController
{
    private readonly IUserService _service;
    public UserController(IUserService service) => _service = service;

    /// <summary>Lấy danh sách người dùng có phân trang và tìm kiếm</summary>
    [HttpGet]
    public async Task<IActionResult> GetList([FromQuery] UserQueryDTO query) =>
        Ok(await _service.GetListAsync(query));

    /// <summary>Lấy chi tiết người dùng theo ID</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id) =>
        Ok(await _service.GetByIdAsync(id));

    /// <summary>Tạo mới người dùng</summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] UserRequestDTO request) =>
        Ok(await _service.CreateAsync(request));

    /// <summary>Cập nhật thông tin người dùng</summary>
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UserUpdateRequestDTO request) =>
        Ok(await _service.UpdateAsync(id, request));

    /// <summary>Xóa người dùng</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id) =>
        Ok(await _service.DeleteAsync(id));

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] UserLoginDTO request) {
        var userAgent = HttpContext.Request.Headers.UserAgent.ToString();
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        return Ok(await _service.LoginAsync(request,userAgent,ipAddress));
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromQuery] string deviceId) {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                 ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                 ?? User.FindFirstValue("sub");
        return Ok(await _service.LogoutAsync(userId, deviceId));
    }

    [AllowAnonymous]
    [HttpPost("refresh-token")]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequestDTO request) {
        var userAgent = HttpContext.Request.Headers.UserAgent.ToString();
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var auTokenVersion = GetAccessTokenVersion();
        if (auTokenVersion == null)
        {
            return Ok(TResponse<RefreshTokenResponseDTO>.FailResponse("Access token không hợp lệ!", 401));
        }
        return Ok(await _service.RefreshTokenAsync(request, userAgent, ipAddress, auTokenVersion.Value));
    }

    private int? GetAccessTokenVersion()
    {
        var header = Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..].Trim()
            : header.Trim();
        if (string.IsNullOrWhiteSpace(token)) return null;

        try
        {
            var claim = new JwtSecurityTokenHandler()
                .ReadJwtToken(token)
                .Claims
                .FirstOrDefault(c => c.Type == CustomClaimTypes.TokenVersion)?.Value;
            return int.TryParse(claim, out var version) ? version : null;
        }
        catch
        {
            return null;
        }
    }
}
