using Elmahata.Application.Printing;
using Shouldly;

namespace Elmahata.UnitTests.Printing;

public class PrintLogoFileTests
{
    [Fact]
    public void Valid_png_is_recognized() =>
        PrintLogoFile.ContentTypeOf(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOwCUgBAAG8APHU9lxzAAAAAElFTkSuQmCC"))
            .ShouldBe(PrintLogoFile.Png);

    [Fact]
    public void Valid_jpeg_is_recognized() =>
        PrintLogoFile.ContentTypeOf(Convert.FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDi6KKK7DkP/9k=")).ShouldBe(PrintLogoFile.Jpeg);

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
