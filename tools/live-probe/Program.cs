using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ParaWorkspace.Desktop.Agent;
using ParaWorkspace.Desktop.Core;
using ParaWorkspace.Desktop.Infrastructure;

// 使用应用自身的 runtime 和协调器驱动真实 Agent，验证读取文件、修改代码和流式事件闭环。
var engine = args.FirstOrDefault() ?? "codex";
var kind = (engine.Equals("direct", StringComparison.OrdinalIgnoreCase) || engine.Equals("claude", StringComparison.OrdinalIgnoreCase)) ? AgentKind.Claude
    : engine.Equals("codex", StringComparison.OrdinalIgnoreCase) ? AgentKind.Codex
    : AgentKind.Codex;

var workspace = Directory.CreateTempSubdirectory("pw-live-" + kind.ToString().ToLowerInvariant() + "-");
var dataDirectory = Directory.CreateTempSubdirectory("pw-live-db-");
var targetFile = Path.Combine(workspace.FullName, "marker.txt");
await File.WriteAllTextAsync(targetFile, "STATUS=PENDING\n");

var services = new ServiceCollection();
services.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Desktop:DatabasePath"] = Path.Combine(dataDirectory.FullName, "workspace.db")
}).Build());
await using var provider = services.BuildServiceProvider();
var repository = provider.GetRequiredService<IWorkspaceRepository>();
await repository.InitializeAsync();

var vault = new EnvironmentCredentialStore();
if (kind == AgentKind.Claude)
{
    var url = Environment.GetEnvironmentVariable("PW_MESSAGES_BASE_URL");
    var model = Environment.GetEnvironmentVariable("PW_MESSAGES_MODEL");
    var key = Environment.GetEnvironmentVariable("PW_MESSAGES_API_KEY");
    Environment.SetEnvironmentVariable("PW_MESSAGES_API_KEY", null);
    if (!ProviderEndpoints.IsValid(url ?? "") || string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(key))
    {
        Console.WriteLine("请配置 PW_MESSAGES_BASE_URL、PW_MESSAGES_MODEL、PW_MESSAGES_API_KEY。");
        return 2;
    }
    var endpoint = new ProviderProfile(Guid.NewGuid(), "Messages probe", url!, model, "", 0,
        true, 2, 600, true, DateTimeOffset.UtcNow);
    await repository.SaveProviderAsync(endpoint);
    await ProviderCredentials.SaveAsync(vault, endpoint, key);
    await repository.SaveAgentProviderAsync(new AgentProviderProfile(Guid.NewGuid(), kind, endpoint.Id,
        endpoint.Name, endpoint.BaseUrl, "", "anthropic", true, DateTimeOffset.UtcNow));
}

await using var relay = new McpHttpRelay(repository, vault);
var registry = new AgentRuntimeRegistry();
IAgentRuntime runtime = kind switch
{
    AgentKind.Claude => new MessagesDesktopRuntime(new MessagesRuntimeOptions(), repository, vault),
    AgentKind.Codex => new CodexDesktopRuntime(new CodexRuntimeOptions(), repository,
        new CodexExecutableDiscovery(() => Environment.GetEnvironmentVariable("PW_CODEX_EXE")),
        vault, relay),
    _ => throw new InvalidOperationException($"不支持的引擎：{kind}")
};
registry.Register(kind, runtime);
await using var coordinator = new AgentRunCoordinator(registry, provider.GetRequiredService<IAgentPersistenceStore>(), maxConcurrency: 2);

var conversation = await repository.CreateConversationAsync(workspace.FullName, "", default, kind);
var approvals = 0;
var verifyNever = args.Contains("--never");
var turnOptions = new AgentTurnOptions(SandboxPolicy.WorkspaceWrite,
    verifyNever ? ApprovalPolicy.Never : ApprovalPolicy.OnRequest);
var participant = new AgentParticipantRequest(
    conversation.Id, kind, conversation, workspace.FullName,
    "Read marker.txt in the current directory, then replace its entire content with the single line STATUS=DONE. Reply with the word APPLIED when finished.",
    turnOptions,
    ApproveCommand: (request, _) =>
    {
        Interlocked.Increment(ref approvals);
        Console.WriteLine($"[approval] {request.Command}");
        return Task.FromResult(!verifyNever);
    },
    RequestUserInput: (request, _) =>
    {
        Console.WriteLine($"[user-input] {request.Question}");
        return Task.FromResult<string?>("STATUS=DONE");
    });

try
{
    var session = await runtime.EnsureSessionAsync(conversation, workspace.FullName, default,
        turnOptions);
    Console.WriteLine($"[session] native={session.CodexThreadId}");
}
catch (Exception ex)
{
    Console.WriteLine($"[session-error] {ex.GetType().Name}: {ex.Message}");
    if (ex.InnerException is { } inner) Console.WriteLine($"[session-inner] {inner.GetType().Name}: {inner.Message}");
}

var dispatch = coordinator.Dispatch(new AgentDispatchRequest([participant]));
var handle = dispatch.Runs.Single();
var text = new System.Text.StringBuilder();
var kinds = new HashSet<AgentEventKind>();
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
try
{
    await foreach (var evt in handle.ReadEventsAsync(timeout.Token))
    {
        if (evt.Event is not { } item) continue;
        kinds.Add(item.Kind);
        if (item.Kind == AgentEventKind.TextDelta && item.Text is { } chunk) text.Append(chunk);
        if (item.Kind == AgentEventKind.Error) Console.WriteLine($"[error] {item.Text}");
    }
    await handle.Completion.WaitAsync(timeout.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("RESULT=TIMEOUT");
    return 2;
}

var snapshot = handle.Snapshot;
var finalContent = File.Exists(targetFile) ? await File.ReadAllTextAsync(targetFile) : "";
Console.WriteLine($"ENGINE={kind.DisplayName()}");
Console.WriteLine($"STATE={snapshot.State}");
Console.WriteLine($"NATIVE_SESSION={(string.IsNullOrWhiteSpace(snapshot.NativeSessionId) ? "<none>" : "present")}");
Console.WriteLine($"EVENT_KINDS={string.Join(",", kinds.OrderBy(x => x.ToString()))}");
Console.WriteLine($"APPROVALS={approvals}");
Console.WriteLine($"REPLY_CHARS={text.Length}");
Console.WriteLine($"FILE_CONTENT={finalContent.Replace("\r", "").Replace("\n", "\\n")}");
Console.WriteLine($"WORKSPACE={workspace.FullName}");

var fileApplied = finalContent.Contains("STATUS=DONE", StringComparison.Ordinal);
var succeeded = snapshot.State == AgentRunState.Succeeded && fileApplied && (!verifyNever || approvals == 0);
Console.WriteLine(succeeded ? "RESULT=PASS" : "RESULT=FAIL");
await runtime.DisposeAsync();
return succeeded ? 0 : 1;

/// <summary>探针用的只读凭据存储：不写入任何持久化位置。</summary>
sealed class EnvironmentCredentialStore : ISecureCredentialStore
{
    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        values[key] = value;
        return Task.CompletedTask;
    }
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(values.TryGetValue(key, out var value) ? value : null);
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        values.Remove(key);
        return Task.CompletedTask;
    }
}
