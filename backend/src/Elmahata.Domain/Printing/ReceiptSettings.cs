namespace Elmahata.Domain.Printing;

public class ReceiptSettings
{
    public int PrintProfileId { get; set; }

    public PrintProfile PrintProfile { get; set; } = null!;

    public bool ShowLogo { get; set; }

    public byte[]? LogoImage { get; set; }

    public bool ShowStoreName { get; set; }

    public bool ShowBranchAddress { get; set; }

    public bool ShowPhone { get; set; }

    public bool ShowCashierName { get; set; }

    public bool ShowCustomerName { get; set; }

    public bool ShowWarrantyTerms { get; set; }

    public string? FooterNote { get; set; }

    public string? SectionsOrderJson { get; set; }

    public byte FontSize { get; set; }

    public byte Copies { get; set; } = 1;
}
