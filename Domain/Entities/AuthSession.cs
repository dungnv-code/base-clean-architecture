namespace Domain.Entities;

public enum AuthSessionStatus
{
    Active,
    Revoked,
    Expired
}

public class AuthSession : BaseEntity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public Guid? TenantId { get; set; }

    public string? DeviceId { get; set; }
    public string DeviceName { get; set; } = string.Empty;
    public string? UserAgent { get; set; }
    public string IpAddress { get; set; } = string.Empty;

    public AuthSessionStatus Status { get; set; } = AuthSessionStatus.Active;
    public DateTime LastUsedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime AbsoluteExpiresAt { get; set; }
    public int TokenVersion { get; set; } = 0;
    public DateTime? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}
