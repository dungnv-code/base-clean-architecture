using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class AuthSessionConfiguration : IEntityTypeConfiguration<AuthSession>
{
    public void Configure(EntityTypeBuilder<AuthSession> e)
    {
        e.ToTable("AuthSessions");
        e.HasKey(x => x.Id);

        e.HasIndex(x => new { x.UserId, x.Status });
        e.HasIndex(x => new { x.UserId, x.DeviceId });
        e.HasIndex(x => x.ExpiresAt);

        e.Property(x => x.DeviceId).HasMaxLength(128);
        e.Property(x => x.DeviceName).HasMaxLength(256);
        e.Property(x => x.UserAgent).HasMaxLength(512);
        e.Property(x => x.IpAddress).HasMaxLength(64);
        e.Property(x => x.RevokedReason).HasMaxLength(256);
        e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        e.Property(x => x.TokenVersion).HasDefaultValue(0);
        e.HasOne(x => x.User)
            .WithMany(u => u.AuthSessions)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
