namespace ParaWorkspace.Desktop.Core;

public enum AgentEventKind { TextDelta, Reasoning, Command, FileChange, McpTool, Approval, Completed, Error, Status, ContextUsage }
public enum ConversationRole { User, Assistant, Tool, System }
public enum SandboxPolicy { ReadOnly, WorkspaceWrite, FullAccess }
public enum ApprovalPolicy { Never, OnRequest, Always }
public enum ReasoningEffort { Default, Low, Medium, High, ExtraHigh }

public sealed record ProjectRecord(Guid Id, string Name, string Path, DateTimeOffset LastOpenedAt, bool IsFavorite = false);
public sealed record ConversationRecord(Guid Id, string Title, string? ProjectPath, string? CodexThreadId, string Model, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool IsArchived = false,
    AgentKind AgentKind = AgentKind.Codex, string? NativeSessionId = null, Guid? AgentProfileId = null,
    Guid? ModelProviderProfileId = null, string? WorkingDirectory = null, WorkspaceExecutionMode IsolationMode = WorkspaceExecutionMode.Direct,
    string? BaseCommitSha = null, string? WorktreeBranch = null);
public sealed record ConversationMessage(Guid Id, Guid ConversationId, ConversationRole Role, string Content, DateTimeOffset CreatedAt, string? EventType = null, string? MetadataJson = null);
public sealed record ProviderProfile(Guid Id, string Name, string BaseUrl, string Model, string ReasoningEffort, int ContextWindow, bool AutoCompact, int RetryCount, int IdleTimeoutSeconds, bool IsDefault, DateTimeOffset UpdatedAt, IReadOnlyList<string>? Models = null,
    IReadOnlyDictionary<string, string>? ModelAliases = null, IReadOnlyDictionary<string, ReasoningMode>? ReasoningModes = null)
{
    public IEnumerable<string> AvailableModels => new[] { Model }.Concat(Models ?? [])
        .Where(model => !string.IsNullOrWhiteSpace(model)).Distinct(StringComparer.Ordinal);

    public ReasoningMode ReasoningModeFor(string model) => ModelReasoning.ResolveMode(model, ReasoningModes?.GetValueOrDefault(model) ?? ReasoningMode.Auto);

    public string DisplayModel(string modelId) =>
        ModelAliases?.GetValueOrDefault(modelId) is { Length: > 0 } name ? name : modelId;
}
public sealed record AgentProviderProfile(Guid Id, AgentKind AgentKind, Guid ModelProviderId, string Name, string BaseUrl, string Model,
    string WireApi, bool IsDefault, DateTimeOffset UpdatedAt, string? WorkingDirectory = null, string? ExecutablePath = null,
    SandboxPolicy? Sandbox = null, ApprovalPolicy? Approval = null, ReasoningEffort? ReasoningEffort = null);
public sealed record McpServerRecord(Guid Id, string Name, string Transport, string Endpoint, bool Enabled, string? CredentialReference, DateTimeOffset UpdatedAt);
public sealed record SkillInfo(string Name, string Description, string Directory, string FilePath);
public sealed record AppSettings(string Theme, string? CodexExecutablePath, string DefaultModel, SandboxPolicy Sandbox, ApprovalPolicy Approval,
    string? LastProjectPath, string? AgentWorkingDirectory = null, string DefaultAgentKinds = "codex",
    WorkspaceExecutionMode DefaultWorkspaceMode = WorkspaceExecutionMode.Direct,
    ReasoningEffort DefaultReasoningEffort = ReasoningEffort.Default);

public static class AgentWorkingDirectoryResolver
{
    public static string Resolve(AgentKind agentKind, string? agentDirectory, string? defaultRoot,
        string? projectPath, string localApplicationData)
    {
        if (!string.IsNullOrWhiteSpace(projectPath))
            return Path.GetFullPath(projectPath.Trim());

        if (!string.IsNullOrWhiteSpace(agentDirectory))
            return Path.GetFullPath(agentDirectory.Trim());

        if (!string.IsNullOrWhiteSpace(defaultRoot))
            return Path.GetFullPath(defaultRoot.Trim());

        var root = string.IsNullOrWhiteSpace(localApplicationData)
            ? Environment.CurrentDirectory
            : localApplicationData;
        return Path.Combine(Path.GetFullPath(root), "ParaWorkspace.Desktop", "agents");
    }

}
public sealed record ContextUsage(string ThreadId, long? ContextWindow, long UsedTokens, long InputTokens,
    long CachedInputTokens, long OutputTokens, long ReasoningOutputTokens)
{
    public double? UsedPercent => ContextWindow is > 0 ? 100d * UsedTokens / ContextWindow.Value : null;
}
public sealed record AgentEvent(AgentEventKind Kind, string? Text = null, string? Name = null, string? Details = null, int? ExitCode = null, string? Path = null, bool IsComplete = false, string? ErrorCode = null, ContextUsage? Usage = null);
public sealed record NativeCommandResult(bool Succeeded, string Message);
public sealed record AgentTurnOptions(SandboxPolicy Sandbox, ApprovalPolicy Approval, ReasoningEffort Effort = ReasoningEffort.Default, bool PlanMode = false);
public sealed record AgentSession(Guid ConversationId, string CodexThreadId, string WorkingDirectory, string? Model = null, AgentTurnOptions? TurnOptions = null, ReasoningMode ReasoningMode = ReasoningMode.Auto);
public sealed record AgentCommandApproval(string Command, string WorkingDirectory, string? Reason);

public interface IWorkspaceRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProjectRecord>> ListProjectsAsync(CancellationToken cancellationToken = default);
    Task<ProjectRecord> UpsertProjectAsync(string path, string? name = null, CancellationToken cancellationToken = default);
    Task RemoveProjectAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ConversationRecord>> ListConversationsAsync(string? search = null, CancellationToken cancellationToken = default);
    Task<ConversationRecord> CreateConversationAsync(string? projectPath, string model, CancellationToken cancellationToken = default,
        AgentKind agentKind = AgentKind.Codex, Guid? agentProfileId = null, Guid? modelProviderProfileId = null,
        WorkspaceExecutionMode isolationMode = WorkspaceExecutionMode.Direct, string? workingDirectory = null);
    Task DeleteConversationAsync(Guid id, CancellationToken cancellationToken = default);
    Task RenameConversationAsync(Guid id, string title, CancellationToken cancellationToken = default);
    Task SaveMessageAsync(ConversationMessage message, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ConversationMessage>> ListMessagesAsync(Guid conversationId, CancellationToken cancellationToken = default);
    Task SetCodexThreadAsync(Guid conversationId, string threadId, CancellationToken cancellationToken = default);
    Task SetConversationWorkspaceAsync(Guid conversationId, string workingDirectory, AgentKind agentKind,
        WorkspaceExecutionMode isolationMode, string? baseCommitSha = null, string? branchName = null,
        CancellationToken cancellationToken = default);
    Task SetConversationAgentAsync(Guid conversationId, AgentKind agentKind, Guid? agentProfileId,
        Guid? modelProviderProfileId, string model, bool resetNativeSession = true,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProviderProfile>> ListProvidersAsync(CancellationToken cancellationToken = default);
    Task SaveProviderAsync(ProviderProfile provider, CancellationToken cancellationToken = default);
    Task DeleteProviderAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AgentProviderProfile>> ListAgentProvidersAsync(CancellationToken cancellationToken = default);
    Task SaveAgentProviderAsync(AgentProviderProfile provider, CancellationToken cancellationToken = default);
    Task DeleteAgentProviderAsync(AgentKind agentKind, Guid modelProviderId, CancellationToken cancellationToken = default);
    Task<AppSettings> GetSettingsAsync(CancellationToken cancellationToken = default);
    Task SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<McpServerRecord>> ListMcpServersAsync(CancellationToken cancellationToken = default);
    Task SaveMcpServerAsync(McpServerRecord server, CancellationToken cancellationToken = default);
}

public interface ISecureCredentialStore
{
    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);
    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}

public interface IAgentRuntime : IAsyncDisposable
{
    Task ConfigureAsync(string? executablePath, string? defaultModel, CancellationToken cancellationToken = default);
    Task<AgentSession> EnsureSessionAsync(ConversationRecord conversation, string workingDirectory, CancellationToken cancellationToken = default,
        AgentTurnOptions? turnOptions = null);
    IAsyncEnumerable<AgentEvent> RunTurnAsync(AgentSession session, string prompt, CancellationToken cancellationToken = default,
        Func<AgentCommandApproval, CancellationToken, Task<bool>>? approveCommand = null,
        IReadOnlyList<AgentAttachment>? attachments = null, SkillInfo? skill = null,
        Func<AgentUserInputRequest, CancellationToken, Task<string?>>? requestUserInput = null);
    Task InterruptAsync(AgentSession session, CancellationToken cancellationToken = default);
    Task<RuntimeStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<string> TestMcpAsync(McpServerRecord server, CancellationToken cancellationToken = default);
    Task<NativeCommandResult> CompactAsync(AgentSession session, CancellationToken cancellationToken = default);
    Task<NativeCommandResult> GetGoalAsync(AgentSession session, CancellationToken cancellationToken = default);
    Task<NativeCommandResult> SetGoalAsync(AgentSession session, string objective, CancellationToken cancellationToken = default);
    Task<NativeCommandResult> SetGoalStatusAsync(AgentSession session, bool paused, CancellationToken cancellationToken = default);
    Task<NativeCommandResult> ClearGoalAsync(AgentSession session, CancellationToken cancellationToken = default);
    Task<NativeCommandResult> ReloadMcpAsync(AgentSession session, CancellationToken cancellationToken = default);
}

public sealed record RuntimeStatus(bool IsConfigured, bool IsRunning, string Executable, string? Version, string Message);

public interface IProjectFileService
{
    Task<IReadOnlyList<FilePreview>> ListFilesAsync(string root, CancellationToken cancellationToken = default);
    Task<FilePreview?> ReadTextFileAsync(string root, string relativePath, CancellationToken cancellationToken = default);
    Task<LinkedFilePreview> ReadLinkedFileAsync(string root, string link, CancellationToken cancellationToken = default);
    Task OpenInExplorerAsync(string path, CancellationToken cancellationToken = default);
}
public sealed record FilePreview(string RelativePath, long Length, bool IsDirectory, string? Preview = null);
public sealed record LinkedFilePreview(string RelativePath, IReadOnlyList<string> Lines, int StartLine, int? FocusLine, bool HasMore);

public interface IProjectPicker
{
    Task<string?> PickFolderAsync(CancellationToken cancellationToken = default);
}


public interface ISkillsCatalog
{
    Task<IReadOnlyList<SkillInfo>> DiscoverAsync(string? projectPath = null, CancellationToken cancellationToken = default);
    Task<string?> ReadAsync(SkillInfo skill, CancellationToken cancellationToken = default);
}
public sealed record ProviderModelsResult(IReadOnlyList<string>? Models, string Message);
public static class ProviderEndpoints
{
    public static bool IsValid(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme is "http" or "https") && string.IsNullOrEmpty(uri.UserInfo)
        && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
}
public interface IProviderConnectionTester
{
    Task<ProviderModelsResult> ListModelsAsync(string baseUrl, string? apiKey, CancellationToken cancellationToken = default);
    Task<(bool Success, string Message)> TestModelAsync(string baseUrl, string model, string? apiKey, CancellationToken ct = default, ReasoningMode mode = ReasoningMode.Auto);
}

public interface IAnthropicConnectionTester
{
    Task<(bool Success, string Message)> TestModelAsync(string baseUrl, string model, string? apiKey, CancellationToken cancellationToken = default, ReasoningMode mode = ReasoningMode.Auto);
}

