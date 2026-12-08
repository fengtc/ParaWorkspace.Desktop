namespace ParaWorkspace.Desktop.Core;

/// <summary>
/// 应用层引擎身份。该值不是模型供应商或模型 ID。
/// </summary>
public enum AgentKind
{
    Codex,
    /// <summary>仅用于读取旧 SQLite 历史记录，当前版本不再注册或启动该引擎。</summary>
    Copilot,
    // 保留旧数据库和安全凭据键使用的引擎标识。
    Claude
}

public static class AgentKindExtensions
{
    public static string DisplayName(this AgentKind kind) => kind switch
    {
        AgentKind.Codex => "Codex 原生",
        AgentKind.Claude => "通用直连",
        _ => kind.ToString()
    };
}

public enum AgentRunState
{
    Queued,
    Starting,
    Running,
    WaitingForApproval,
    WaitingForUserInput,
    Stopping,
    Succeeded,
    Failed,
    Cancelled,
    StopUnconfirmed
}

public enum WorkspaceExecutionMode
{
    Direct,
    Worktree
}

public enum AgentInteractionKind
{
    Approval,
    UserInput
}

public sealed record AgentProfileReference(
    Guid Id,
    AgentKind Kind,
    string DisplayName,
    string ModelId,
    string? ModelProviderProfileId = null,
    string? ExecutablePath = null,
    string? RuntimeVersion = null,
    bool IsEnabled = true);

public sealed record AgentSessionIdentity(
    Guid ConversationId,
    AgentKind AgentKind,
    Guid? AgentProfileId,
    string? NativeSessionId,
    string WorkingDirectory,
    string? ModelId,
    WorkspaceExecutionMode ExecutionMode = WorkspaceExecutionMode.Direct,
    string? BaseCommitSha = null,
    string? WorktreeBranch = null);

public sealed record AgentInteractionRequest(
    Guid RequestId,
    Guid DispatchId,
    Guid RunId,
    Guid ConversationId,
    AgentKind AgentKind,
    AgentInteractionKind Kind,
    string WorkingDirectory,
    string Operation,
    string? Prompt = null,
    IReadOnlyList<string>? Options = null,
    string? NativeRequestType = null,
    DateTimeOffset? CreatedAt = null);

public sealed record AgentInteractionResponse(
    Guid RequestId,
    bool Accepted,
    string? Text = null,
    IReadOnlyList<string>? SelectedOptions = null);

public sealed record AgentUserInputRequest(
    Guid RequestId,
    Guid ConversationId,
    AgentKind AgentKind,
    string WorkingDirectory,
    string Question,
    IReadOnlyList<string> Options,
    bool AllowFreeText,
    string? NativeRequestType = null,
    Guid DispatchId = default,
    Guid RunId = default);

public sealed record AgentParticipantRequest(
    Guid ConversationId,
    AgentKind AgentKind,
    ConversationRecord Conversation,
    string WorkingDirectory,
    string Prompt,
    AgentTurnOptions? TurnOptions = null,
    Guid? AgentProfileId = null,
    WorkspaceExecutionMode ExecutionMode = WorkspaceExecutionMode.Direct,
    string? BaseCommitSha = null,
    string? WorktreeBranch = null,
    Func<AgentCommandApproval, CancellationToken, Task<bool>>? ApproveCommand = null,
    Func<AgentUserInputRequest, CancellationToken, Task<string?>>? RequestUserInput = null,
    IReadOnlyList<AgentAttachment>? Attachments = null,
    SkillInfo? Skill = null);

public sealed record AgentDispatchRequest
{
    public AgentDispatchRequest(
        IReadOnlyList<AgentParticipantRequest> participants,
        Guid? dispatchId = null,
        Guid? comparisonGroupId = null)
    {
        Participants = participants;
        DispatchId = dispatchId;
        ComparisonGroupId = comparisonGroupId;
        EffectiveDispatchId = dispatchId ?? Guid.NewGuid();
        EffectiveComparisonGroupId = comparisonGroupId ?? EffectiveDispatchId;
    }

    public IReadOnlyList<AgentParticipantRequest> Participants { get; }
    public Guid? DispatchId { get; }
    public Guid? ComparisonGroupId { get; }
    public Guid EffectiveDispatchId { get; }
    public Guid EffectiveComparisonGroupId { get; }
}

public sealed record AgentRunSnapshot(
    Guid DispatchId,
    Guid ComparisonGroupId,
    Guid RunId,
    Guid ConversationId,
    AgentKind AgentKind,
    AgentRunState State,
    string WorkingDirectory,
    string? ModelId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Error = null,
    string? NativeSessionId = null,
    string? Output = null);

public sealed record AgentRunEvent(
    Guid DispatchId,
    Guid ComparisonGroupId,
    Guid RunId,
    Guid ConversationId,
    AgentKind AgentKind,
    AgentRunState State,
    AgentEvent? Event,
    DateTimeOffset CreatedAt,
    string? Error = null);

public sealed record AgentTabView(
    Guid ConversationId,
    AgentKind AgentKind,
    string Title,
    AgentRunState State,
    bool IsActive,
    string? Error = null);

public sealed record WorkspaceExecutionRequest(
    string ProjectPath,
    WorkspaceExecutionMode Mode,
    Guid ComparisonGroupId,
    AgentKind AgentKind,
    string? BaseCommitSha = null,
    string? BranchName = null);

public sealed record WorkspaceExecutionResult(
    bool Succeeded,
    string WorkingDirectory,
    WorkspaceExecutionMode Mode,
    string? BaseCommitSha = null,
    string? BranchName = null,
    string? Error = null);

public interface IWorkspaceExecutionService
{
    Task<WorkspaceExecutionResult> PrepareAsync(WorkspaceExecutionRequest request, CancellationToken cancellationToken = default);
    Task<NativeCommandResult> ValidateAdoptionAsync(string sourceDirectory, string targetDirectory, CancellationToken cancellationToken = default);
}

