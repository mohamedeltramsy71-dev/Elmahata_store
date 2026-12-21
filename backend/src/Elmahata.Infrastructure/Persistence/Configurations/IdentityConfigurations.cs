using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class IdentityConfigurations :
    IEntityTypeConfiguration<User>,
    IEntityTypeConfiguration<Role>,
    IEntityTypeConfiguration<Permission>,
    IEntityTypeConfiguration<RolePermission>,
    IEntityTypeConfiguration<UserRole>,
    IEntityTypeConfiguration<UserPermission>,
    IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        SignInColumns.Configure(builder);

        builder.Property(user => user.FullName).HasMaxLength(150);
        builder.Property(user => user.UserName).HasMaxLength(50);
        builder.Property(user => user.Email).HasMaxLength(256);
        builder.Property(user => user.PhoneNumber).HasMaxLength(20);

        builder.HasIndex(user => user.UserName).IsUnique();
        builder.HasIndex(user => user.Email).IsUnique().HasFilter("[Email] IS NOT NULL");

        builder.HasOne(user => user.Branch)
            .WithMany()
            .HasForeignKey(user => user.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.Property(role => role.Name).HasMaxLength(100);
        builder.Property(role => role.Description).HasMaxLength(300);

        builder.HasIndex(role => new { role.Scope, role.Name }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.Property(permission => permission.Code).HasMaxLength(100);
        builder.Property(permission => permission.Module).HasMaxLength(50);
        builder.Property(permission => permission.Page).HasMaxLength(50);
        builder.Property(permission => permission.NameAr).HasMaxLength(150);

        builder.HasIndex(permission => permission.Code).IsUnique();
    }

    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.HasKey(link => new { link.RoleId, link.PermissionId });

        builder.HasOne(link => link.Role)
            .WithMany(role => role.RolePermissions)
            .HasForeignKey(link => link.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(link => link.Permission)
            .WithMany()
            .HasForeignKey(link => link.PermissionId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.HasKey(link => new { link.UserId, link.RoleId });

        builder.HasOne(link => link.User)
            .WithMany(user => user.UserRoles)
            .HasForeignKey(link => link.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(link => link.Role)
            .WithMany()
            .HasForeignKey(link => link.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<UserPermission> builder)
    {
        builder.HasKey(link => new { link.UserId, link.PermissionId });

        builder.HasOne(link => link.User)
            .WithMany(user => user.UserPermissions)
            .HasForeignKey(link => link.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(link => link.Permission)
            .WithMany()
            .HasForeignKey(link => link.PermissionId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_RefreshTokens_SingleOwner",
            "([UserId] IS NOT NULL AND [CustomerAccountId] IS NULL) OR "
            + "([UserId] IS NULL AND [CustomerAccountId] IS NOT NULL)"));

        builder.Property(token => token.TokenHash).HasMaxLength(200);
        builder.Property(token => token.AccessTokenHash).HasMaxLength(200).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(token => token.AccessTokenHash).IsUnique().HasFilter("[AccessTokenHash] IS NOT NULL");
        builder.Property(token => token.CreatedByIp).HasMaxLength(45);
        builder.Property(token => token.DeviceName).HasMaxLength(100);

        builder.HasIndex(token => token.TokenHash).IsUnique();

        builder.HasOne(token => token.User)
            .WithMany()
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(token => token.CustomerAccount)
            .WithMany()
            .HasForeignKey(token => token.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
