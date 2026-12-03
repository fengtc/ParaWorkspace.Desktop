using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Infrastructure;

public sealed class GitProjectDiffService : IProjectDiffService
{
    private const int ChangeListLimit = 1_000_000;
    private const int PatchLimit = 120_000;

    public async Task<IReadOnlyList<GitChange>> ListChangesAsync(string projectPath, CancellationToken cancellationToken = default)
    {
        var worktree = await RunGitAsync(projectPath, ["rev-parse", "--is-inside-work-tree"], 32, cancellationToken);
        if (worktree.ExitCode != 0 || worktree.Output.Trim() != "true")
            throw new InvalidOperationException("无法读取此目录的 Git 工作树。请确认目录属于当前用户可访问的 Git 仓库。");

        var unstagedTask = RunGitAsync(projectPath,
            ["diff", "--relative", "--no-ext-diff", "--no-textconv", "--find-renames", "--name-status", "-z", "--"], ChangeListLimit, cancellationToken);
        var stagedTask = RunGitAsync(projectPath,
            ["diff", "--relative", "--no-ext-diff", "--no-textconv", "--find-renames", "--cached", "--name-status", "-z", "--"], ChangeListLimit, cancellationToken);
        var untrackedTask = RunGitAsync(projectPath,
            ["ls-files", "--others", "--exclude-standard", "-z", "--"], ChangeListLimit, cancellationToken);
        var results = await Task.WhenAll(unstagedTask, stagedTask, untrackedTask);
        if (results.Any(result => result.ExitCode != 0))
            throw new InvalidOperationException("Git 无法读取项目的变更列表。");
        if (results.Any(result => result.IsTruncated))
            throw new InvalidOperationException("变更文件太多，无法完整显示列表。");

        return
        [
            .. ParseChanges(results[0].Output, GitChangeScope.Unstaged),
            .. ParseChanges(results[1].Output, GitChangeScope.Staged),
            .. results[2].Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Select(path => new GitChange(path, "?", GitChangeScope.Untracked))
        ];
    }

    public async Task<GitPatch> ReadPatchAsync(string projectPath, GitChange change, CancellationToken cancellationToken = default)
    {
        string[] arguments;
        if (change.Scope == GitChangeScope.Untracked)
        {
            arguments = ["diff", "--no-index", "--no-ext-diff", "--no-textconv", "--no-color", "--", "/dev/null", change.Path];
        }
        else
        {
            var tracked = new List<string> { "diff", "--relative", "--no-ext-diff", "--no-textconv", "--no-color", "--find-renames" };
            if (change.Scope == GitChangeScope.Staged) tracked.Add("--cached");
            tracked.Add("--");
            if (change.OldPath is not null) tracked.Add(change.OldPath);
            tracked.Add(change.Path);
            arguments = [.. tracked];
        }

        var result = await RunGitAsync(projectPath, arguments, PatchLimit, cancellationToken);
        if (result.ExitCode != 0 && !(change.Scope == GitChangeScope.Untracked && result.ExitCode == 1))
            throw new InvalidOperationException("无法读取此文件的 Diff。文件可能已移动或删除。");
        return new(result.Output, result.IsTruncated);
    }

    private static IEnumerable<GitChange> ParseChanges(string output, GitChangeScope scope)
    {
        var fields = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < fields.Length;)
        {
            var status = fields[i++];
            var source = fields[i++];
            if ((status[0] is 'R' or 'C') && i < fields.Length)
                yield return new(fields[i++], status, scope, source);
            else
                yield return new(source, status, scope);
        }
    }

    private static async Task<(int ExitCode, string Output, bool IsTruncated)> RunGitAsync(
        string projectPath, string[] arguments, int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Directory.Exists(projectPath))
            throw new InvalidOperationException("项目目录已不存在。");

        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = projectPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var argument in new[] { "--no-optional-locks", "--literal-pathspecs", "-c", "core.fsmonitor=false" }.Concat(arguments))
            start.ArgumentList.Add(argument);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var variable in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_EXTERNAL_DIFF" })
            start.Environment.Remove(variable);

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException("无法启动 Git。请确认 git 已安装并加入 PATH。", ex);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        var errorTask = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
        var buffer = new char[4096];
        var output = new StringBuilder();
        var truncated = false;
        try
        {
            int read;
            while ((read = await process.StandardOutput.ReadAsync(buffer.AsMemory(), ct)) != 0)
            {
                var count = Math.Min(read, limit - output.Length);
                output.Append(buffer, 0, count);
                truncated |= count < read;
            }
            await Task.WhenAll(process.WaitForExitAsync(ct), errorTask);
            return (process.ExitCode, output.ToString(), truncated);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("Git 读取超时，请刷新后重试。");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
            }
            try { await errorTask; }
            catch (OperationCanceledException) { }
        }
    }
}
