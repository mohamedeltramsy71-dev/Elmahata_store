namespace Elmahata.Application.Abstractions;

/// <summary>Why the database refused to save.</summary>
public enum SaveConflict
{
    /// <summary>Someone else changed the same row first.</summary>
    Concurrency = 1,

    /// <summary>A value that must be unique already exists.</summary>
    DuplicateValue = 2,

    /// <summary>The database stopped the operation because another one held the same rows: a deadlock or a lock timeout.</summary>
    LockConflict = 3,
}

public interface ISaveConflictDetector
{
    /// <summary>Returns null when the failure is not a conflict.</summary>
    SaveConflict? Detect(Exception exception);
}
