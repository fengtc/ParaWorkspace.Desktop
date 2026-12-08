using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Infrastructure;

/// <summary>
/// 从指定提交或当前 HEAD 创建独立的 Git worktree，主工作树和暂存区保留在原处。
/// </summary>
public sealed class WorkspaceExecutionService : IWorkspaceExecutionService
{
    public async Task<WorkspaceExecutionResult> PrepareAsync(WorkspaceExecutionRequest request, CancellationToken cancellationToken = default)
    {
        var projectPath = Path.GetFullPath(request.ProjectPath);
        if (!Directory.Exists(projectPath)) return Failed(projectPath, request.Mode, "项目目录不存在。");
        if (request.Mode == WorkspaceExecutionMode.Direct)
            return new(true, projectPath, request.Mode);

        var repository = await GitAsync(projectPath, ["rev-parse", "--show-toplevel"], cancellationToken);
        if (!repository.Succeeded) return Failed(projectPath, request.Mode, "项目不是可用的 Git 工作树。");
        var root = Path.GetFullPath(repository.Output.Trim());
        var baseSha = request.BaseCommitSha;
        if (string.IsNullOrWhiteSpace(baseSha))
        {
            var head = await GitAsync(root, ["rev-parse", "HEAD"], cancellationToken);
            if (!head.Succeeded) return Failed(projectPath, request.Mode, "无法确定 Worktree 基准提交。");
            baseSha = head.Output.Trim();
        }
        else
        {
            var verify = await GitAsync(root, ["cat-file", "-e", $"{baseSha}^{{commit}}"], cancellationToken);
            if (!verify.Succeeded) return Failed(projectPath, request.Mode, "指定的 Worktree 基准提交不存在。");
        }

        var branch = string.IsNullOrWhiteSpace(request.BranchName)
            ? $"codex/pw-{request.ComparisonGroupId:N}-{request.AgentKind.ToString().ToLowerInvariant()}"
            : request.BranchName.Trim();
        var worktreeRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ParaWorkspace.Desktop", "worktrees", request.ComparisonGroupId.ToString("N"));
        Directory.CreateDirectory(worktreeRoot);
        var worktreePath = Path.Combine(worktreeRoot, request.AgentKind.ToString().ToLowerInvariant());
        if (Directory.Exists(worktreePath))
            return Failed(worktreePath, request.Mode, "该比较参与者的 Worktree 已存在。请从工作区管理入口清理或继续已有会话。");

        var created = await GitAsync(root, ["worktree", "add", "--detach", worktreePath, baseSha], cancellationToken);
        if (!created.Succeeded) return Failed(worktreePath, request.Mode, $"创建 Worktree 失败：{created.Error}");
        var branchResult = await GitAsync(worktreePath, ["switch", "-c", branch], cancellationToken);
        if (!branchResult.Succeeded)
        {
            await GitAsync(root, ["worktree", "remove", "--force", worktreePath], CancellationToken.None);
            return Failed(worktreePath, request.Mode, $"创建 Worktree 分支失败：{branchResult.Error}");
        }
        return new(true, worktreePath, request.Mode, baseSha, branch);
    }

    public Task<NativeCommandResult> ValidateAdoptionAsync(string sourceDirectory, string targetDirectory, CancellationToken cancellationToken = default)
    {
        var source = Path.GetFullPath(sourceDirectory);
        var target = Path.GetFullPath(targetDirectory);
        if (!Directory.Exists(source) || !Directory.Exists(target))
            return Task.FromResult(new NativeCommandResult(false, "结果来源或目标目录不存在。"));
        if (PathsOverlap(source, target))
            return Task.FromResult(new NativeCommandResult(false, "来源和目标目录重叠，已阻止结果采用。"));
        return Task.FromResult(new NativeCommandResult(true, "来源和目标目录通过基础隔离检查，可继续预览 Git 补丁。"));
    }

    private static WorkspaceExecutionResult Failed(string path, WorkspaceExecutionMode mode, string error) =>
        new(false, path, mode, Error: error);

    private static bool PathsOverlap(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase)
        || left.StartsWith(right + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
        || right.StartsWith(left + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static async Task<GitResult> GitAsync(string workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (Win32Exception ex) { return new(false, "", $"无法启动 Git：{ex.Message}"); }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = await process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return new(process.ExitCode == 0, output, error);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            return new(false, "", "Git 操作超时。");
        }
    }

    private sealed record GitResult(bool Succeeded, string Output, string Error);
}
