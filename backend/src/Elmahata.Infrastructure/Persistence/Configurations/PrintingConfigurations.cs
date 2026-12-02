using Elmahata.Domain.Printing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class PrintingConfigurations :
    IEntityTypeConfiguration<PrintProfile>,
    IEntityTypeConfiguration<BarcodeLabelSettings>,
    IEntityTypeConfiguration<ReceiptSettings>,
    IEntityTypeConfiguration<TerminalPrinter>
{
    private const int MaxLogoBytes = 200 * 1024;

    public void Configure(EntityTypeBuilder<PrintProfile> builder)
    {
        builder.Property(profile => profile.Name).HasMaxLength(100);
        builder.Property(profile => profile.WidthMm).HasPrecision(6, 2);
        builder.Property(profile => profile.HeightMm).HasPrecision(6, 2);

        // One default profile per branch and kind.
        builder.HasIndex(profile => new { profile.BranchId, profile.Kind })
            .IsUnique()
            .HasFilter("[IsDefault] = 1");

        // A name is used once per kind in a branch.
        builder.HasIndex(profile => new { profile.BranchId, profile.Kind, profile.Name }).IsUnique();

        builder.HasOne(profile => profile.Branch)
            .WithMany()
            .HasForeignKey(profile => profile.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<BarcodeLabelSettings> builder)
    {
        builder.HasKey(settings => settings.PrintProfileId);

        builder.Property(settings => settings.MarginTopMm).HasPrecision(6, 2);
        builder.Property(settings => settings.MarginLeftMm).HasPrecision(6, 2);
        builder.Property(settings => settings.BarcodeHeightMm).HasPrecision(6, 2);
        builder.Property(settings => settings.GapBetweenLabelsMm).HasPrecision(6, 2);
        builder.Property(settings => settings.StoreNameText).HasMaxLength(100);
        builder.Property(settings => settings.FontName).HasMaxLength(50);

        builder.HasOne(settings => settings.PrintProfile)
            .WithOne(profile => profile.BarcodeLabelSettings)
            .HasForeignKey<BarcodeLabelSettings>(settings => settings.PrintProfileId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ReceiptSettings> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_ReceiptSettings_LogoSize",
            $"[LogoImage] IS NULL OR DATALENGTH([LogoImage]) <= {MaxLogoBytes}"));

        builder.HasKey(settings => settings.PrintProfileId);

        builder.Property(settings => settings.FooterNote).HasMaxLength(500);

        builder.HasOne(settings => settings.PrintProfile)
            .WithOne(profile => profile.ReceiptSettings)
            .HasForeignKey<ReceiptSettings>(settings => settings.PrintProfileId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<TerminalPrinter> builder)
    {
        builder.Property(printer => printer.PrinterName).HasMaxLength(200);

        builder.HasIndex(printer => new { printer.TerminalId, printer.Kind }).IsUnique();

        builder.HasOne(printer => printer.Terminal)
            .WithMany()
            .HasForeignKey(printer => printer.TerminalId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(printer => printer.PrintProfile)
            .WithMany()
            .HasForeignKey(printer => printer.PrintProfileId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
