namespace Domain.Entities;

public class RefreshToken : BaseEntity
{
    public Guid SessionId { get; set; }
    public AuthSession Session { get; set; } = null!;

    public string TokenHash { get; set; } = string.Empty;
    public Guid FamilyId { get; set; }
    public Guid? ReplacedById { get; set; }
    public RefreshToken? ReplacedBy { get; set; }

    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }

    public bool IsActive => RevokedAt is null && UsedAt is null && ExpiresAt > DateTime.UtcNow;
}
