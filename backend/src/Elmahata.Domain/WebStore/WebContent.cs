using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public enum WebPageRule : byte { Featured = 1, Cheapest = 2, BestSelling = 3 }
public enum WebVideoPosition : byte { HomeTop = 1, HomeBottom = 2, Product = 3 }
public enum WebContactStatus : byte { Sending = 1, Sent = 2, Failed = 3 }

public sealed class WebPage : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public long? CoverImageId { get; set; }
    public WebPageRule Rule { get; set; }
    public long? CategoryId { get; set; }
    public int? BrandId { get; set; }
    public int TakeCount { get; set; }
    public int SortOrder { get; set; }
    public bool IsPublished { get; set; }
}

public sealed class WebVideo : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public string YouTubeId { get; set; } = string.Empty;
    public WebVideoPosition Position { get; set; }
    public int SortOrder { get; set; }
    public int DurationSeconds { get; set; }
    public bool IsActive { get; set; }
}

public sealed class WebContactMessage : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public Guid PublicId { get; set; }
    public string SenderName { get; set; } = string.Empty;
    public string ReplyTo { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public WebContactStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }
    public DateTime LastAttemptAtUtc { get; set; }
    public int Attempts { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
