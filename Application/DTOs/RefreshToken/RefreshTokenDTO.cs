#nullable disable
namespace Application.DTOs.RefreshToken;

public class RefreshTokenRequestDTO
{
    public string Token { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
}
public class RefreshTokenResponseDTO
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}
