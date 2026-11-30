namespace Elmahata.Application.Abstractions;

public interface IDatabasePing
{
    /// <summary>Completes when the database answers, and throws when it does not.</summary>
    Task PingAsync(CancellationToken cancellationToken);
}
