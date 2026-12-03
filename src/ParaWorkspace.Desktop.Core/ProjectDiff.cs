namespace ParaWorkspace.Desktop.Core;

public enum GitChangeScope { Unstaged, Staged, Untracked }

public sealed record GitChange(string Path, string Status, GitChangeScope Scope, string? OldPath = null);
public sealed record GitPatch(string Text, bool IsTruncated);

public interface IProjectDiffService
{
    Task<IReadOnlyList<GitChange>> ListChangesAsync(string projectPath, CancellationToken cancellationToken = default);
    Task<GitPatch> ReadPatchAsync(string projectPath, GitChange change, CancellationToken cancellationToken = default);
}
