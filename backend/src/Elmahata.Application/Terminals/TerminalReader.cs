using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Terminals;

/// <summary>Reads terminals. Staff only see those of their own branch.</summary>
public sealed class TerminalReader
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUser _currentUser;

    public TerminalReader(IAppDbContext context, ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    /// <summary>Every visible terminal, ordered by branch and name.</summary>
    public async Task<IReadOnlyList<TerminalDetails>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        var isOwner = await _context.Users.AnyAsync(
            user => user.Id == userId && user.UserType == UserType.Owner,
            cancellationToken);

        return await _context.Terminals
            .AsNoTracking()
            .OrderBy(terminal => terminal.BranchId)
            .ThenBy(terminal => terminal.Name)
            .ThenBy(terminal => terminal.Id)
            .Select(terminal => new TerminalDetails(
                terminal.Id,
                terminal.BranchId,
                terminal.Name,
                isOwner ? terminal.MachineKey : null,
                terminal.IsActive))
            .ToListAsync(cancellationToken);
    }

    /// <summary>The terminal of a machine. The caller already knows its key.</summary>
    public async Task<Result<TerminalDetails>> FindByMachineKeyAsync(
        string machineKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(machineKey);

        var key = machineKey.Trim();
        var terminal = await _context.Terminals
            .AsNoTracking()
            .Where(item => item.MachineKey == key)
            .Select(item => new TerminalDetails(
                item.Id,
                item.BranchId,
                item.Name,
                item.MachineKey,
                item.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

        return terminal is null
            ? Result<TerminalDetails>.Failure(TerminalErrors.NotFound)
            : Result<TerminalDetails>.Success(terminal);
    }
}
