using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

/// <summary>Columns shared by staff users and customer accounts.</summary>
internal static class SignInColumns
{
    public static void Configure<TAccount>(EntityTypeBuilder<TAccount> builder)
        where TAccount : LoginAccount
    {
        builder.Property(account => account.PasswordHash).HasMaxLength(500);
        builder.Property(account => account.GoogleSubject).HasMaxLength(100);

        builder.HasIndex(account => account.GoogleSubject)
            .IsUnique()
            .HasFilter("[GoogleSubject] IS NOT NULL");
    }
}
