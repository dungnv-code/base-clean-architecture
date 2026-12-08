
using Application.DTOs.RefreshToken;
using Application.DTOs.User;
using Application.IServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Application.Constants;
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
    public async Task<IActionResult> Login([FromBody] UserLoginDTO request)
    {
        var userAgent = HttpContext.Request.Headers.UserAgent.ToString();
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        return Ok(await _service.LoginAsync(request, userAgent, ipAddress));
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var sidRaw = User.FindFirstValue(CustomClaimTypes.SessionId);
        return Ok(await _service.LogoutAsync(sidRaw));
    }

    [AllowAnonymous]
    [HttpPost("refresh-token")]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequestDTO request)
    {
        var userAgent = HttpContext.Request.Headers.UserAgent.ToString();
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        return Ok(await _service.RefreshTokenAsync(request, userAgent, ipAddress));
    }

    [Authorize]
    [HttpPost("LogoutAllSessions")]
    public async Task<IActionResult> LogOutAllSesions()
    {
        return Ok(await _service.LogoutAllSessionAsync());
    }

    [Authorize]
    [HttpGet("GetAllSessions")]
    public async Task<IActionResult> GetAllSessions()
    {
        return Ok(await _service.GetAllSessionsAsync());
    }

    [Authorize]
    [HttpGet("GetMySessions")]
    public async Task<IActionResult> GetMySessions()
    {
        var userIdRaw = User.FindFirstValue(CustomClaimTypes.UserId);
        return Ok(await _service.GetMySessionsAsync(userIdRaw));
    }

    [Authorize]
    [HttpPost("RevokeSession")]
    public async Task<IActionResult> RevokeSession([FromQuery] Guid IdSession)
    {
        var IdUser = User.FindFirstValue(CustomClaimTypes.UserId);
        return Ok(await _service.RevokeSessionAsync(IdSession, IdUser));
    }

    [AllowAnonymous]
    [HttpPost("TestSendEmail")]
    public async Task<IActionResult> TestSendEmail([FromQuery] string emailTo)
    {
        await _service.TestSendEmailAsync(emailTo);
        return Ok();
    }

}
