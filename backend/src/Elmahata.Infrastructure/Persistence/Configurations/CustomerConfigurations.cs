using Elmahata.Domain.Customers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfigurations :
    IEntityTypeConfiguration<CustomerAccount>,
    IEntityTypeConfiguration<CustomerPasswordReset>
{
    public void Configure(EntityTypeBuilder<CustomerAccount> builder)
    {
        SignInColumns.Configure(builder);

        builder.Property(account => account.Email).HasMaxLength(256);

        builder.HasIndex(account => account.CustomerId).IsUnique();
        builder.HasIndex(account => account.Email).IsUnique();

        builder.HasOne<Customer>()
            .WithOne()
            .HasForeignKey<CustomerAccount>(account => account.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CustomerPasswordReset> builder)
    {
        builder.Property(reset => reset.TokenHash).HasMaxLength(200);
        builder.HasIndex(reset => reset.TokenHash);

        builder.HasOne(reset => reset.CustomerAccount)
            .WithMany()
            .HasForeignKey(reset => reset.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
