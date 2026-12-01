using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> e)
    {
        e.ToTable("Users");
        e.HasIndex(x => x.Email).IsUnique();

        e.Property(x => x.SecurityStamp).HasMaxLength(64);
        e.Property(x => x.TokenVersion).HasDefaultValue(0);
    }
}


