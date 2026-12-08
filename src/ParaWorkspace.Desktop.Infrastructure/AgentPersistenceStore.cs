using Microsoft.EntityFrameworkCore;
using System.Data;

namespace ParaWorkspace.Desktop.Infrastructure;

/// <summary>
/// 为运行协调器提供独立于 Razor 组件生命周期的本地持久化。
/// 每次操作创建自己的 DbContext，避免并行 Agent 共用非线程安全上下文。
/// </summary>
public interface IAgentPersistenceStore
{
    Task SaveRunAsync(AgentRunEntity run, CancellationToken cancellationToken = default);
    Task<AgentRunEntity?> GetRunAsync(Guid runId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AgentRunEntity>> ListActiveRunsAsync(CancellationToken cancellationToken = default);
    Task<bool> UpdateRunAsync(Guid runId, string status, string? partialOutput = null, string? error = null,
        DateTimeOffset? startedAt = null, DateTimeOffset? completedAt = null,
        DateTimeOffset? stopRequestedAt = null, bool? stopConfirmed = null,
        CancellationToken cancellationToken = default);
    Task AppendEventAsync(AgentEventEntity @event, CancellationToken cancellationToken = default);
    Task<bool> TryAcquireWorkspaceLeaseAsync(string workingDirectory, string ownerId, string? runId,
        TimeSpan duration, CancellationToken cancellationToken = default);
    Task ReleaseWorkspaceLeaseAsync(string workingDirectory, string ownerId, string? runId = null,
        CancellationToken cancellationToken = default);
}

public sealed class AgentPersistenceStore(IDbContextFactory<DesktopDbContext> factory) : IAgentPersistenceStore
{
    public async Task SaveRunAsync(AgentRunEntity run, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var existing = await db.AgentRuns.FindAsync([run.Id], cancellationToken);
        if (existing is null)
        {
            db.AgentRuns.Add(run);
        }
        else
        {
            db.Entry(existing).CurrentValues.SetValues(run);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AgentRunEntity?> GetRunAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.AgentRuns.AsNoTracking().SingleOrDefaultAsync(x => x.Id == runId, cancellationToken);
    }

    public async Task<IReadOnlyList<AgentRunEntity>> ListActiveRunsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.AgentRuns.AsNoTracking()
            .Where(x => x.Status == "queued" || x.Status == "starting" || x.Status == "running"
                || x.Status == "waiting_approval" || x.Status == "waiting_user_input" || x.Status == "stopping")
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> UpdateRunAsync(Guid runId, string status, string? partialOutput = null, string? error = null,
        DateTimeOffset? startedAt = null, DateTimeOffset? completedAt = null,
        DateTimeOffset? stopRequestedAt = null, bool? stopConfirmed = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var run = await db.AgentRuns.FindAsync([runId], cancellationToken);
        if (run is null) return false;
        run.Status = status;
        if (partialOutput is not null) run.PartialOutput = partialOutput;
        if (error is not null) run.Error = error;
        if (startedAt is not null) run.StartedAt = startedAt;
        if (completedAt is not null) run.CompletedAt = completedAt;
        if (stopRequestedAt is not null) run.StopRequestedAt = stopRequestedAt;
        if (stopConfirmed is not null) run.StopConfirmed = stopConfirmed.Value;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task AppendEventAsync(AgentEventEntity @event, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var duplicate = await db.AgentEvents.AnyAsync(x => x.RunId == @event.RunId && x.Sequence == @event.Sequence, cancellationToken);
        if (duplicate) return;
        db.AgentEvents.Add(@event);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryAcquireWorkspaceLeaseAsync(string workingDirectory, string ownerId, string? runId,
        TimeSpan duration, CancellationToken cancellationToken = default)
    {
        var normalizedPath = NormalizePath(workingDirectory);
        if (string.IsNullOrWhiteSpace(ownerId)) throw new ArgumentException("租约持有者不能为空", nameof(ownerId));
        if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        // Serializable makes SQLite acquire the write reservation before reading
        // the lease table, avoiding a deferred-transaction upgrade race.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var leases = await db.WorkspaceLeases.ToListAsync(cancellationToken);
        var expired = leases.Where(x => x.ExpiresAt <= now).ToList();
        if (expired.Count > 0) db.WorkspaceLeases.RemoveRange(expired);
        leases.RemoveAll(x => x.ExpiresAt <= now);
        var stale = leases.Where(x => PathsOverlap(x.WorkingDirectory, normalizedPath)
            && IsStaleDesktopOwner(x.OwnerId)
            && !(string.Equals(x.OwnerId, ownerId, StringComparison.Ordinal)
                && string.Equals(x.RunId, runId, StringComparison.Ordinal))).ToList();
        if (stale.Count > 0)
        {
            db.WorkspaceLeases.RemoveRange(stale);
            leases.RemoveAll(x => stale.Any(item => item.WorkingDirectory == x.WorkingDirectory
                && item.OwnerId == x.OwnerId && item.RunId == x.RunId));
        }
        var conflict = leases.FirstOrDefault(lease => PathsOverlap(lease.WorkingDirectory, normalizedPath)
            && !(string.Equals(lease.OwnerId, ownerId, StringComparison.Ordinal)
                && string.Equals(lease.RunId, runId, StringComparison.Ordinal)));
        if (conflict is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var current = leases.FirstOrDefault(x => string.Equals(x.WorkingDirectory, normalizedPath, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.OwnerId, ownerId, StringComparison.Ordinal)
            && string.Equals(x.RunId, runId, StringComparison.Ordinal));
        if (current is null)
        {
            db.WorkspaceLeases.Add(new WorkspaceLeaseEntity
            {
                WorkingDirectory = normalizedPath,
                OwnerId = ownerId,
                RunId = runId,
                AcquiredAt = now,
                ExpiresAt = now.Add(duration)
            });
        }
        else
        {
            current.AcquiredAt = now;
            current.ExpiresAt = now.Add(duration);
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task ReleaseWorkspaceLeaseAsync(string workingDirectory, string ownerId, string? runId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedPath = NormalizePath(workingDirectory);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var lease = await db.WorkspaceLeases.SingleOrDefaultAsync(x => x.WorkingDirectory == normalizedPath
            && x.OwnerId == ownerId && (runId == null || x.RunId == runId), cancellationToken);
        if (lease is null) return;
        db.WorkspaceLeases.Remove(lease);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("工作目录不能为空", nameof(path));
        var full = Path.GetFullPath(path);
        try
        {
            var resolved = new DirectoryInfo(full).ResolveLinkTarget(returnFinalTarget: true);
            if (resolved is not null) full = resolved.FullName;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        var root = Path.GetPathRoot(full);
        return root is not null && string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            ? full
            : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static bool PathsOverlap(string left, string right)
    {
        left = NormalizePath(left);
        right = NormalizePath(right);
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
            || IsWithin(left, right)
            || IsWithin(right, left);
    }

    private static bool IsWithin(string candidate, string parent)
    {
        var relative = Path.GetRelativePath(parent, candidate);
        return relative != "." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !string.Equals(relative, "..", StringComparison.Ordinal);
    }

    private static bool IsStaleDesktopOwner(string ownerId)
    {
        if (!ownerId.StartsWith("desktop-", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = ownerId.Split('-', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || !int.TryParse(parts[1], out var processId)) return true;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return process.HasExited;
        }
        catch (ArgumentException) { return true; }
        catch (InvalidOperationException) { return true; }
    }
}
