using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using OpenAI.CodexSdk.AppServer;
using OpenAI.CodexSdk.AppServer.Protocol;
using ParaWorkspace.Desktop.Core;
using ApprovalProtocol = OpenAI.CodexSdk.AppServer.Protocol.V1;
using DesktopSandbox = ParaWorkspace.Desktop.Core.SandboxPolicy;

namespace ParaWorkspace.Desktop.Agent;

public sealed class CodexDesktopRuntime(CodexRuntimeOptions options, IWorkspaceRepository repository, CodexExecutableDiscovery discovery, ISecureCredentialStore credentials, IMcpHttpRelay mcpRelay) : IAgentRuntime
{
    private readonly ConcurrentDictionary<Guid, RuntimeSession> sessions = new();

    public Task ConfigureAsync(string? executablePath, string? defaultModel, CancellationToken ct = default)
    {
        options.ExecutablePath = string.IsNullOrWhiteSpace(executablePath) ? "codex" : executablePath.Trim();
        if (!string.IsNullOrWhiteSpace(defaultModel)) options.DefaultModel = defaultModel.Trim();
        return Task.CompletedTask;
    }
    public async Task<AgentSession> EnsureSessionAsync(ConversationRecord conversation, string workingDirectory, CancellationToken ct = default,
        AgentTurnOptions? turnOptions = null)
    {
        var current = sessions.GetOrAdd(conversation.Id, _ => new RuntimeSession(conversation.Id));
        await current.Gate.WaitAsync(ct);
        try
        {
            return await EnsureSessionCoreAsync(current, conversation, workingDirectory, turnOptions, ct);
        }
        finally
        {
            current.Gate.Release();
        }
    }

    private async Task<AgentSession> EnsureSessionCoreAsync(RuntimeSession current, ConversationRecord conversation,
        string workingDirectory, AgentTurnOptions? turnOptions, CancellationToken ct)
    {
        var resolved = await AgentProviderResolver.ResolveForAgentAsync(repository, credentials, AgentKind.Codex,
            options.ImportUserConfig, options.UserConfigPath, options.DefaultModel, ct);
        var executable = discovery.Find(resolved.AgentProfile?.ExecutablePath ?? options.ExecutablePath)
            ?? throw new InvalidOperationException("未找到 Codex 引擎，请检查应用安装是否完整。");
        var provider = resolved.Profile;
        if (provider is null || !ProviderEndpoints.IsValid(provider.BaseUrl))
            throw new InvalidOperationException("请在模型商管理页选择可用的模型商。");
        var model = AgentProviderResolver.ResolveModel(conversation, provider);
        var mode = provider.ReasoningModeFor(model);
        var keyRevision = string.IsNullOrWhiteSpace(resolved.ApiKey) ? null :
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(resolved.ApiKey)));
        var providerVersion = (provider.Id, provider.UpdatedAt, executable, model, keyRevision);
        var servers = (await repository.ListMcpServersAsync(ct)).Where(s => s.Enabled).OrderBy(s => s.Id).ToArray();
        var mcpRevision = string.Join(";", servers.Select(s => $"{s.Id:N}:{s.UpdatedAt.UtcTicks}"));
        turnOptions ??= await GetDefaultTurnOptionsAsync(ct);
        var sandbox = turnOptions.Sandbox switch
        {
            DesktopSandbox.ReadOnly => SandboxMode.ReadOnly,
            DesktopSandbox.FullAccess => SandboxMode.DangerFullAccess,
            _ => SandboxMode.WorkspaceWrite
        };
        var approval = GetApprovalPolicy(turnOptions.Approval);
        if (current.Client is { } previousClient && (string.IsNullOrWhiteSpace(conversation.CodexThreadId)
            || !string.Equals(current.WorkingDirectory, workingDirectory, StringComparison.OrdinalIgnoreCase)
            || current.ProviderVersion != providerVersion || current.McpRevision != mcpRevision))
        {
            current.Client = null;
            current.ThreadAttached = false;
            await previousClient.DisposeAsync();
        }
        if (current.Client is null)
        {
            current.Client = await CodexAppServerClient.StartAsync(await BuildClientOptionsAsync(
                provider, resolved.ApiKey, model, mode, executable, workingDirectory, servers, ct), ct);
            current.Client.RegisterRequestHandler<ApprovalProtocol.CommandExecutionRequestApprovalParams, ApprovalProtocol.CommandExecutionRequestApprovalResponse>(
                "item/commandExecution/requestApproval", (request, token) => HandleCommandApprovalAsync(current, request, token));
            current.WorkingDirectory = workingDirectory;
            current.ProviderVersion = providerVersion;
            current.McpRevision = mcpRevision;
        }
        if (string.IsNullOrWhiteSpace(model))
        {
            var config = await current.Client.ConfigReadAsync(new ConfigReadParams { Cwd = workingDirectory }, ct);
            model = config.Config.Model.GetValueOrDefault();
        }
        Optional<string?> modelOverride = string.IsNullOrWhiteSpace(model) ? default(Optional<string?>) : model;
        if (!current.ThreadAttached)
        {
            var threadToResume = current.ThreadId ?? conversation.CodexThreadId;
            if (string.IsNullOrWhiteSpace(threadToResume))
            {
                var started = await current.Client.ThreadStartAsync(new ThreadStartParams { Cwd = workingDirectory, Model = modelOverride, Sandbox = sandbox, ApprovalPolicy = approval }, ct);
                current.ThreadId = started.Thread.Id;
            }
            else
            {
                try
                {
                    var resumed = await current.Client.ThreadResumeAsync(new ThreadResumeParams { ThreadId = threadToResume, Cwd = workingDirectory, Model = modelOverride, Sandbox = sandbox, ApprovalPolicy = approval }, ct);
                    current.ThreadId = resumed.Thread.Id;
                }
                catch (CodexAppServerException ex) when (ex.Message.Contains("no rollout found", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("thread not found", StringComparison.OrdinalIgnoreCase))
                {
                    // A local database can outlive the app-server rollout store. Start
                    // a fresh thread so an old conversation remains usable.
                    var started = await current.Client.ThreadStartAsync(new ThreadStartParams { Cwd = workingDirectory, Model = modelOverride, Sandbox = sandbox, ApprovalPolicy = approval }, ct);
                    current.ThreadId = started.Thread.Id;
                }
            }
            await repository.SetCodexThreadAsync(conversation.Id, current.ThreadId, ct);
            current.ThreadAttached = true;
        }
        return new AgentSession(conversation.Id, current.ThreadId!, current.WorkingDirectory!, model, turnOptions, mode);
    }

    private async Task<AgentTurnOptions> GetDefaultTurnOptionsAsync(CancellationToken ct)
    {
        await Task.CompletedTask;
        return new(DesktopSandbox.WorkspaceWrite, ApprovalPolicy.OnRequest, ReasoningEffort.Default);
    }

    private async Task<CodexAppServerClientOptions> BuildClientOptionsAsync(ProviderProfile provider, string? key, string model, ReasoningMode mode,
        string executable, string workingDirectory, IReadOnlyList<McpServerRecord> servers, CancellationToken cancellationToken)
    {
        var home = DesktopCodexPaths.Home;
        Directory.CreateDirectory(home);
        var authentication = string.IsNullOrWhiteSpace(key) ? "" : ", env_key=\"CODEX_API_KEY\"";
        var requiresAuthentication = string.IsNullOrWhiteSpace(key) ? "false" : "true";
        var arguments = new List<string>
        {
            "-c", $"model=\"{EscapeToml(model)}\"",
            "-c", "model_provider=\"paraworkspace\"",
            "-c", $"model_providers.paraworkspace={{name=\"{EscapeToml(provider.Name)}\", base_url=\"{EscapeToml(provider.BaseUrl.TrimEnd('/'))}\", wire_api=\"responses\", requires_openai_auth={requiresAuthentication}{authentication}}}"
        };
        if (ModelReasoning.Resolve(model, mode, ReasoningEffort.Default).ResponsesEffort is { } startupEffort)
        {
            arguments.Add("-c");
            arguments.Add($"model_reasoning_effort=\"{startupEffort}\"");
        }
        if (provider.ContextWindow > 0)
        {
            arguments.Add("-c");
            arguments.Add($"model_context_window={provider.ContextWindow.ToString(CultureInfo.InvariantCulture)}");
        }
        var environment = new Dictionary<string, string?> { ["CODEX_HOME"] = home, ["CODEX_API_KEY"] = string.IsNullOrWhiteSpace(key) ? null : key };
        await DesktopMcpConfiguration.AppendAsync(servers, mcpRelay, arguments, environment, cancellationToken);
        return new CodexAppServerClientOptions
        {
            ExecutablePath = executable,
            WorkingDirectory = workingDirectory,
            StartupTimeout = TimeSpan.FromSeconds(Math.Max(5, options.StartupTimeoutSeconds)),
            Arguments = arguments,
            EnvironmentVariables = environment
        };
    }

    public async Task<string> TestMcpAsync(McpServerRecord server, CancellationToken ct = default)
    {
        if (!server.Enabled) return "请先保存并启用此 MCP 服务。";
        Directory.CreateDirectory(DesktopCodexPaths.Home);
        var executable = discovery.Find(options.ExecutablePath) ?? throw new InvalidOperationException("未找到 Codex 引擎。");
        var arguments = new List<string>();
        var environment = new Dictionary<string, string?> { ["CODEX_HOME"] = DesktopCodexPaths.Home, ["CODEX_API_KEY"] = null };
        await DesktopMcpConfiguration.AppendAsync([server], mcpRelay, arguments, environment, ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(35));
        await using var client = await CodexAppServerClient.StartAsync(new CodexAppServerClientOptions
        {
            ExecutablePath = executable, WorkingDirectory = DesktopCodexPaths.Home,
            Arguments = arguments, EnvironmentVariables = environment
        }, timeout.Token);
        var name = DesktopMcpConfiguration.ServerName(server);
        var status = await client.McpServerStatusListAsync(new ListMcpServerStatusParams { ServerName = name, Detail = McpServerStatusDetail.Full }, timeout.Token);
        var entry = status.Data.FirstOrDefault(x => x.Name == name);
        if (entry is null || entry.ToolsError.GetValueOrDefault() is not null ||
            (entry.Tools.Count == 0 && entry.RuntimeStatus.GetValueOrDefault() != McpServerConnectionStatus.Connected))
            return "工具发现失败。请检查服务地址、凭据和传输方式。";
        return $"已连接，发现 {entry.Tools.Count} 个工具。{string.Join("、", entry.Tools.Keys.Order())}";
    }

    public Task<NativeCommandResult> CompactAsync(AgentSession session, CancellationToken ct = default) =>
        WithSessionClientAsync(session, async (client, threadId) =>
        {
            await client.ThreadCompactStartAsync(new ThreadCompactStartParams { ThreadId = threadId }, ct);
            return new NativeCommandResult(true, "已调用 App Server 原生协议 thread/compact/start，正在压缩当前会话上下文。");
        }, ct);

    public Task<NativeCommandResult> GetGoalAsync(AgentSession session, CancellationToken ct = default) =>
        WithSessionClientAsync(session, async (client, threadId) =>
        {
            var response = await client.ThreadGoalGetAsync(new ThreadGoalGetParams { ThreadId = threadId }, ct);
            var goal = response.Goal.GetValueOrDefault();
            return new NativeCommandResult(true, goal is null
                ? "当前会话没有活动目标。"
                : $"当前会话目标（{goal.Status}）：{goal.Objective}");
        }, ct);

    public Task<NativeCommandResult> SetGoalAsync(AgentSession session, string objective, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(objective))
            return Task.FromResult(new NativeCommandResult(false, "请在 /goal 后输入会话目标。"));

        return WithSessionClientAsync(session, async (client, threadId) =>
        {
            var response = await client.ThreadGoalSetAsync(new ThreadGoalSetParams
            {
                ThreadId = threadId,
                Objective = objective.Trim(),
                Origin = ThreadGoalMutationOrigin.User,
                Status = ThreadGoalStatus.Active
            }, ct);
            return new NativeCommandResult(true, $"已通过 App Server 原生协议 thread/goal/set 设置目标：{response.Goal.Objective}");
        }, ct);
    }

    public Task<NativeCommandResult> SetGoalStatusAsync(AgentSession session, bool paused, CancellationToken ct = default) =>
        WithSessionClientAsync(session, async (client, threadId) =>
        {
            var response = await client.ThreadGoalSetAsync(new ThreadGoalSetParams
            {
                ThreadId = threadId,
                Origin = ThreadGoalMutationOrigin.User,
                Status = paused ? ThreadGoalStatus.Paused : ThreadGoalStatus.Active
            }, ct);
            var action = paused ? "暂停" : "恢复";
            return new NativeCommandResult(true, $"已通过 App Server 原生协议 thread/goal/set {action}当前会话目标：{response.Goal.Objective}");
        }, ct);

    public Task<NativeCommandResult> ClearGoalAsync(AgentSession session, CancellationToken ct = default) =>
        WithSessionClientAsync(session, async (client, threadId) =>
        {
            var response = await client.ThreadGoalClearAsync(new ThreadGoalClearParams
            {
                ThreadId = threadId,
                Origin = ThreadGoalMutationOrigin.User
            }, ct);
            return new NativeCommandResult(true, response.Cleared
                ? "已通过 App Server 原生协议 thread/goal/clear 清除当前会话目标。"
                : "当前会话没有可清除的目标。");
        }, ct);

    public Task<NativeCommandResult> ReloadMcpAsync(AgentSession session, CancellationToken ct = default) =>
        WithSessionClientAsync(session, async (client, _) =>
        {
            await client.ConfigMcpServerReloadAsync(ct);
            return new NativeCommandResult(true, "已调用 App Server 原生协议 config/mcpServer/reload，MCP 配置正在刷新。");
        }, ct);

    private async Task<T> WithSessionClientAsync<T>(AgentSession session,
        Func<CodexAppServerClient, string, Task<T>> action, CancellationToken ct)
    {
        if (!sessions.TryGetValue(session.ConversationId, out var current))
            throw new InvalidOperationException("Codex 会话尚未初始化");

        await current.Gate.WaitAsync(ct);
        try
        {
            if (current.Client is null || !current.ThreadAttached || current.ThreadId != session.CodexThreadId)
                throw new InvalidOperationException("Codex 会话尚未初始化");
            return await action(current.Client, current.ThreadId);
        }
        finally
        {
            current.Gate.Release();
        }
    }

    private static string EscapeToml(string? value) => (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");

    public async IAsyncEnumerable<AgentEvent> RunTurnAsync(AgentSession session, string prompt,
        [EnumeratorCancellation] CancellationToken ct = default,
        Func<AgentCommandApproval, CancellationToken, Task<bool>>? approveCommand = null,
        IReadOnlyList<AgentAttachment>? attachments = null, SkillInfo? skill = null,
        Func<AgentUserInputRequest, CancellationToken, Task<string?>>? requestUserInput = null)
    {
        if (!sessions.TryGetValue(session.ConversationId, out var current)) throw new InvalidOperationException("Codex 会话尚未初始化");
        await current.Gate.WaitAsync(ct);
        current.Running = true;
        try
        {
            var client = current.Client;
            if (client is null || !current.ThreadAttached || current.ThreadId != session.CodexThreadId)
                throw new InvalidOperationException("Codex 会话尚未初始化");
            var turnOptions = session.TurnOptions ?? await GetDefaultTurnOptionsAsync(ct);
            current.AllowCommandsWithoutPrompt = turnOptions.Approval == ApprovalPolicy.Never;
            if (approveCommand is not null)
                current.Approval = new(approveCommand, ct);

            OpenAI.CodexSdk.AppServer.Protocol.SandboxPolicy sandbox = turnOptions.Sandbox switch
            {
                DesktopSandbox.ReadOnly => new ReadOnlySandboxPolicy(),
                DesktopSandbox.FullAccess => new DangerFullAccessSandboxPolicy(),
                _ => new WorkspaceWriteSandboxPolicy()
            };
            var input = BuildTurnInput(prompt, attachments).ToList();
            if (skill is not null)
            {
                var catalog = await client.SkillsListAsync(new SkillsListParams
                {
                    Cwds = new[] { session.WorkingDirectory }, ForceReload = true
                }, ct);
                var match = catalog.Data.SelectMany(entry => entry.Skills).FirstOrDefault(candidate =>
                    string.Equals(Path.GetFullPath(candidate.Path), Path.GetFullPath(skill.FilePath), StringComparison.OrdinalIgnoreCase));
                if (match is null || !match.Enabled)
                    throw new InvalidOperationException($"Codex 未加载技能「{skill.Name}」。请检查技能清单和启用状态。");
                input.Add(new SkillUserInput { Name = match.Name, Path = match.Path });
            }
            var notifications = client.Subscribe(ct);
            var level = ModelReasoning.Resolve(session.Model, session.ReasoningMode, turnOptions.Effort).ResponsesEffort;
            Optional<string?> effort = level is null ? default(Optional<string?>) : level;
            var turn = await client.TurnStartAsync(new TurnStartParams
            {
                ThreadId = session.CodexThreadId,
                Input = input,
                Cwd = session.WorkingDirectory,
                Model = string.IsNullOrWhiteSpace(session.Model) ? default(Optional<string?>) : session.Model,
                Effort = effort,
                SandboxPolicy = sandbox,
                ApprovalPolicy = GetApprovalPolicy(turnOptions.Approval),
                ApprovalsReviewer = ApprovalsReviewer.User,
                CollaborationMode = turnOptions.PlanMode
                    ? new CollaborationMode
                    {
                        Mode = ModeKind.Plan,
                        Settings = new Settings
                        {
                            Model = session.Model ?? "",
                            ReasoningEffort = effort
                        }
                    }
                    : default(Optional<CollaborationMode?>)
            }, ct);
            current.TurnId = turn.Turn.Id;
            yield return new(AgentEventKind.Status, "Codex 正在执行", IsComplete: false);
            await foreach (var notification in notifications.WithCancellation(ct))
            {
                if (!string.Equals(notification.ThreadId, session.CodexThreadId, StringComparison.Ordinal)) continue;
                if (notification.TurnId is not null && !string.Equals(notification.TurnId, current.TurnId, StringComparison.Ordinal)) continue;
                if (notification.Parameters is ThreadTokenUsageUpdatedNotification usage)
                {
                    var last = usage.TokenUsage.Last;
                    yield return new(AgentEventKind.ContextUsage, Usage: new(usage.ThreadId,
                        usage.TokenUsage.ModelContextWindow.GetValueOrDefault(), last.TotalTokens, last.InputTokens,
                        last.CachedInputTokens, last.OutputTokens, last.ReasoningOutputTokens));
                    continue;
                }
                if (notification.Parameters is TurnCompletedNotification completed && completed.Turn.Id == current.TurnId)
                {
                    if (completed.Turn.Status == TurnStatus.Failed)
                    {
                        var message = completed.Turn.Error.GetValueOrDefault()?.Message ?? "Codex 本轮执行失败";
                        if (message.Contains("503", StringComparison.Ordinal) && message.Contains("/responses", StringComparison.OrdinalIgnoreCase))
                            message = "模型商暂时不可用（HTTP 503）。请稍后重试，或切换其他模型商或模型。" + Environment.NewLine + message;
                        yield return new(AgentEventKind.Error, message, notification.Method, ErrorCode: "codex.turn_failed", IsComplete: true);
                    }
                    else
                    {
                        yield return new(AgentEventKind.Completed, "执行完成", IsComplete: true);
                    }
                    break;
                }
                var kind = notification.Method == "item/agentMessage/delta"
                    ? AgentEventKind.TextDelta
                    : notification.Method.Contains("command", StringComparison.OrdinalIgnoreCase)
                        ? AgentEventKind.Command
                        : notification.Method.Contains("file", StringComparison.OrdinalIgnoreCase) || notification.Method.Contains("patch", StringComparison.OrdinalIgnoreCase)
                            ? AgentEventKind.FileChange
                            : notification.Method.Contains("mcp", StringComparison.OrdinalIgnoreCase)
                                ? AgentEventKind.McpTool
                                : AgentEventKind.Status;
                var payload = JsonSerializer.Serialize(notification.Parameters, notification.Parameters.GetType(), CodexAppServerClient.CreateSerializerOptions());
                var text = (notification.Parameters as AgentMessageDeltaNotification)?.Delta;
                yield return new(kind, text, notification.Method, payload);
            }
        }
        finally { current.Approval = null; current.TurnId = null; current.Running = false; current.Gate.Release(); }
    }

    private static IReadOnlyList<UserInput> BuildTurnInput(string prompt, IReadOnlyList<AgentAttachment>? attachments)
    {
        if (attachments is null || attachments.Count == 0)
            return [new TextUserInput { Text = prompt }];

        var text = new StringBuilder();
        var input = new List<UserInput>();
        foreach (var attachment in attachments)
        {
            var name = JsonSerializer.Serialize(attachment.Name);
            if (attachment.ImageMediaType is { } mediaType)
            {
                text.Append("图片附件 ").AppendLine(name);
                input.Add(new ImageUserInput { Url = $"data:{mediaType};base64,{Convert.ToBase64String(attachment.Image.Span)}" });
            }
            else
            {
                text.Append("文本附件 ").AppendLine(name)
                    .AppendLine(attachment.Text)
                    .AppendLine("文本附件结束")
                    .AppendLine();
            }
        }

        text.AppendLine().AppendLine("用户提问").Append(string.IsNullOrWhiteSpace(prompt) ? "请查看这些附件并概述内容。" : prompt);
        input.Insert(0, new TextUserInput { Text = text.ToString() });
        return input;
    }

    private static AskForApproval GetApprovalPolicy(ApprovalPolicy approval) => new StringAskForApproval
    {
        Value = approval switch
        {
            ApprovalPolicy.Never => StringAskForApprovalValue.Never,
            ApprovalPolicy.Always => StringAskForApprovalValue.Untrusted,
            _ => StringAskForApprovalValue.OnRequest
        }
    };

    private static async Task<ApprovalProtocol.CommandExecutionRequestApprovalResponse> HandleCommandApprovalAsync(
        RuntimeSession session, ApprovalProtocol.CommandExecutionRequestApprovalParams request, CancellationToken ct)
    {
        var approval = session.Approval;
        var command = request.Command.GetValueOrDefault();
        var mayAccept = request.AvailableDecisions.GetValueOrDefault()?.Any(
            decision => decision is ApprovalProtocol.StringCommandExecutionApprovalDecision) ?? true;
        var accepted = false;
        if (approval is not null && mayAccept && !string.IsNullOrWhiteSpace(command)
            && request.NetworkApprovalContext.GetValueOrDefault() is null
            && request.ThreadId == session.ThreadId && (session.TurnId is null || request.TurnId == session.TurnId))
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct, approval.Token);
            try
            {
                accepted = session.AllowCommandsWithoutPrompt || await approval.Prompt(new(command,
                    request.Cwd.GetValueOrDefault() ?? session.WorkingDirectory ?? "", request.Reason.GetValueOrDefault()), cancellation.Token);
                accepted = accepted && !cancellation.IsCancellationRequested;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        }

        return new ApprovalProtocol.CommandExecutionRequestApprovalResponse
        {
            Decision = accepted
                ? new ApprovalProtocol.StringCommandExecutionApprovalDecision { Value = ApprovalProtocol.StringCommandExecutionApprovalDecisionValue.Accept }
                : new ApprovalProtocol.StringCommandExecutionApprovalDecisionDB868C0C { Value = ApprovalProtocol.StringCommandExecutionApprovalDecisionValueDB868C0C.Decline }
        };
    }

    public async Task InterruptAsync(AgentSession session, CancellationToken ct = default)
    {
        if (sessions.TryGetValue(session.ConversationId, out var current) && current.Client is not null && current.TurnId is not null) await current.Client.TurnInterruptAsync(new TurnInterruptParams { ThreadId = session.CodexThreadId, TurnId = current.TurnId }, ct);
    }
    public Task<RuntimeStatus> GetStatusAsync(CancellationToken ct = default) { var executable = discovery.Find(options.ExecutablePath); var running = sessions.Values.Any(x => x.Running); return Task.FromResult(new RuntimeStatus(executable is not null, running, executable ?? options.ExecutablePath, null, executable is null ? "未找到 Codex 可执行程序" : running ? "Codex 正在执行" : "Codex 已就绪")); }
    public async ValueTask DisposeAsync() { foreach (var s in sessions.Values) if (s.Client is not null) await s.Client.DisposeAsync(); sessions.Clear(); }
    private static string Classify(Exception ex) => ex switch { FileNotFoundException => "codex.not_found", TimeoutException => "codex.start_timeout", _ when ex.Message.Contains("429") => "provider.rate_limited", _ when ex.Message.Contains("503") || ex.Message.Contains("502") => "provider.unavailable", _ => "codex.error" };
    private sealed record TurnApproval(Func<AgentCommandApproval, CancellationToken, Task<bool>> Prompt, CancellationToken Token);
    private sealed class RuntimeSession(Guid id)
    {
        public Guid Id { get; } = id;
        public CodexAppServerClient? Client;
        public string? ThreadId;
        public bool ThreadAttached;
        public (Guid Id, DateTimeOffset UpdatedAt, string Executable, string Model, string? KeyRevision) ProviderVersion;
        public string? McpRevision;
        public volatile string? TurnId;
        public string? WorkingDirectory;
        public bool Running;
        public bool AllowCommandsWithoutPrompt;
        public volatile TurnApproval? Approval;
        public SemaphoreSlim Gate { get; } = new(1, 1);
    }
}



