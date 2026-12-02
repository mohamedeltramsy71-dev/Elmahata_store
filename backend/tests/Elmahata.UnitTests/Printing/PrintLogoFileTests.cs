using Elmahata.Application.Printing;
using Shouldly;

namespace Elmahata.UnitTests.Printing;

public class PrintLogoFileTests
{
    [Fact]
    public void Png_is_known_by_its_signature() =>
        PrintLogoFile.ContentTypeOf([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00])
            .ShouldBe(PrintLogoFile.Png);

    [Fact]
    public void Jpeg_is_known_by_its_signature() =>
        PrintLogoFile.ContentTypeOf([0xFF, 0xD8, 0xFF, 0xE1]).ShouldBe(PrintLogoFile.Jpeg);

    [Fact]
    public void Other_files_are_not_pictures()
    {
        PrintLogoFile.ContentTypeOf("GIF89a"u8).ShouldBeNull();
        PrintLogoFile.ContentTypeOf([0x89, 0x50, 0x4E]).ShouldBeNull();
        PrintLogoFile.ContentTypeOf([]).ShouldBeNull();
    }

    [Fact]
    public void Logo_is_limited_to_200_kilobytes() =>
        PrintLogoFile.MaxBytes.ShouldBe(204_800);
}
