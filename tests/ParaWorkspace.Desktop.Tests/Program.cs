using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using ParaWorkspace.Desktop.Core;
using ParaWorkspace.Desktop.Infrastructure;
using ParaWorkspace.Desktop.Agent;

var failures = new List<string>();
var passed = 0;
await Run("Unix MCP 命令保留带空格路径和空参数", () =>
{
    var args = DesktopMcpConfiguration.SplitUnixCommand("""'/Applications/My Tools/node' "dir with spaces" '' a\ b '$HOME'""");
    Assert(args.SequenceEqual(["/Applications/My Tools/node", "dir with spaces", "", "a b", "$HOME"]), "Unix 参数拆分不正确");
    try
    {
        DesktopMcpConfiguration.SplitUnixCommand("node 'broken");
        throw new InvalidOperationException("应拒绝未闭合的命令引号");
    }
    catch (FormatException) { }
    return Task.CompletedTask;
});
await Run("SQLite 初始化与重启恢复", async () =>
{
    var root = Path.Combine(Path.GetTempPath(), "pw-desktop-tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    var dbPath = Path.Combine(root, "workspace.db"); var services = new ServiceCollection(); services.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Desktop:DatabasePath"] = dbPath }).Build()); await using var provider = services.BuildServiceProvider(); var repo = provider.GetRequiredService<IWorkspaceRepository>(); await repo.InitializeAsync();
    var project = await repo.UpsertProjectAsync(root, "测试项目"); var conversation = await repo.CreateConversationAsync(project.Path, "gpt-test"); await repo.SaveMessageAsync(new(Guid.NewGuid(), conversation.Id, ConversationRole.User, "hello", DateTimeOffset.UtcNow)); await repo.SetCodexThreadAsync(conversation.Id, "thread-test");
    var settings = await repo.GetSettingsAsync();
    var agentDirectory = Path.Combine(root, "agent-default");
    await repo.SaveSettingsAsync(settings with
    {
        DefaultModel = "gpt-test-2", AgentWorkingDirectory = agentDirectory,
        DefaultAgentKinds = "claude", DefaultWorkspaceMode = WorkspaceExecutionMode.Direct,
        DefaultReasoningEffort = ReasoningEffort.High
    });
    Assert(Directory.Exists(agentDirectory), "保存 Agent 工作目录后未创建目录");
    var savedSettings = await repo.GetSettingsAsync();
    Assert(savedSettings.AgentWorkingDirectory == Path.GetFullPath(agentDirectory), "Agent 工作目录未规范化保存");
    Assert(savedSettings.DefaultAgentKinds == "claude"
        && savedSettings.DefaultWorkspaceMode == WorkspaceExecutionMode.Direct
        && savedSettings.DefaultReasoningEffort == ReasoningEffort.High, "公共默认值未持久化");
    Directory.Delete(agentDirectory, recursive: true);
    await repo.InitializeAsync();
    Assert(Directory.Exists(agentDirectory), "启动初始化未恢复 Agent 工作目录");
    var codexDirectory = AgentWorkingDirectoryResolver.Resolve(AgentKind.Codex, null, agentDirectory, null,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    var configuredConversation = await repo.CreateConversationAsync(project.Path, "gpt-test-2", agentKind: AgentKind.Codex,
        workingDirectory: codexDirectory);
    Assert(configuredConversation.WorkingDirectory == Path.GetFullPath(codexDirectory) && Directory.Exists(codexDirectory),
        "新会话未保存或初始化 Agent 专属工作目录");
    var defaultProvider = (await repo.ListProvidersAsync()).Single(x => x.IsDefault);
    Assert(defaultProvider.ContextWindow == 0, "新 Provider 应使用自动上下文");
    await using (var legacy = await provider.GetRequiredService<IDbContextFactory<DesktopDbContext>>().CreateDbContextAsync())
        await legacy.Database.ExecuteSqlRawAsync("DROP TABLE provider_model_catalogs");
    await repo.InitializeAsync();
    Assert((await repo.ListProvidersAsync()).Single().AvailableModels.SequenceEqual([defaultProvider.Model]), "旧供应商的默认模型未保留");
    await repo.SaveProviderAsync(defaultProvider with { ContextWindow = 300_000 });
    var restarted = services.BuildServiceProvider().GetRequiredService<IWorkspaceRepository>(); await restarted.InitializeAsync(); var conversations = await restarted.ListConversationsAsync(); var messages = await restarted.ListMessagesAsync(conversation.Id); var providers = await restarted.ListProvidersAsync(); Assert(conversations.Any(x => x.CodexThreadId == "thread-test"), "thread id 未恢复"); Assert(messages.Count == 1 && messages[0].Content == "hello", "消息未恢复"); Assert(providers.Count > 0, "默认 Provider 未初始化");
    var restoredProvider = providers.Single(x => x.IsDefault);
    Assert(restoredProvider.ContextWindow == 300_000, "Provider 上下文窗口未恢复");
    await restarted.SaveProviderAsync(restoredProvider with { ContextWindow = 0 });
    Assert((await repo.ListProvidersAsync()).Single(x => x.IsDefault).ContextWindow == 0, "Provider 上下文窗口未恢复自动");
    var second = restoredProvider with
    {
        Id = Guid.NewGuid(), Name = "第二供应商", Model = "second", Models = ["second", "vision", "second"],
        ModelAliases = new Dictionary<string, string> { ["second"] = "日常模型" },
        ReasoningModes = new Dictionary<string, ReasoningMode> { ["second"] = ReasoningMode.LevelsWithoutMedium }
    };
    await restarted.SaveProviderAsync(second);
    var switched = (await repo.ListProvidersAsync()).Single(x => x.IsDefault);
    Assert(switched.ReasoningModeFor("second") == ReasoningMode.LevelsWithoutMedium
        && restoredProvider.ReasoningModeFor("second") == ReasoningMode.ServiceDefault, "模型推理配置未正确持久化或跨模型商泄漏");
    Assert(switched.Id == second.Id && switched.AvailableModels.SequenceEqual(["second", "vision"]), "当前供应商或模型列表未持久化");
    Assert(switched.Model == "second" && switched.DisplayModel("second") == "日常模型", "模型 ID 或显示名称未正确恢复");
    Assert(switched.DisplayModel("vision") == "vision", "无映射的模型未使用原 ID");
    await restarted.SaveProviderAsync(switched with { ModelAliases = new Dictionary<string, string>() });
    Assert((await repo.ListProvidersAsync()).Single(x => x.IsDefault).DisplayModel("second") == "second", "清空显示名称后未回退到模型 ID");
});
await Run("Agent 默认工作目录沿用项目目录", () =>
{
    var root = Path.Combine(Path.GetTempPath(), "pw-agent-directories", Guid.NewGuid().ToString("N"));
    Assert(AgentWorkingDirectoryResolver.Resolve(AgentKind.Codex, null, root, root, "C:\\Users\\test") == Path.GetFullPath(root),
        "项目目录未优先于默认 Agent 目录");
    return Task.CompletedTask;
});
await Run("旧 SQLite 版本化迁移与幂等初始化", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-legacy-db-");
    ServiceProvider? provider = null;
    try
    {
        var dbPath = Path.Combine(root.FullName, "workspace.db");
        await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE projects (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, Path TEXT NOT NULL, LastOpenedAt TEXT NOT NULL, IsFavorite INTEGER NOT NULL DEFAULT 0);
                CREATE UNIQUE INDEX ix_projects_path ON projects(Path);
                CREATE TABLE conversations (Id TEXT NOT NULL PRIMARY KEY, Title TEXT NOT NULL, ProjectPath TEXT NULL, CodexThreadId TEXT NULL, Model TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL, IsArchived INTEGER NOT NULL DEFAULT 0);
                CREATE INDEX ix_conversations_updated ON conversations(UpdatedAt);
                CREATE TABLE messages (Id TEXT NOT NULL PRIMARY KEY, ConversationId TEXT NOT NULL, Role INTEGER NOT NULL, Content TEXT NOT NULL, CreatedAt TEXT NOT NULL, EventType TEXT NULL, MetadataJson TEXT NULL);
                CREATE INDEX ix_messages_conversation_created ON messages(ConversationId, CreatedAt);
                CREATE TABLE settings (Id INTEGER NOT NULL PRIMARY KEY, Theme TEXT NOT NULL DEFAULT 'system', CodexExecutablePath TEXT NULL, DefaultModel TEXT NOT NULL DEFAULT '', Sandbox INTEGER NOT NULL DEFAULT 1, Approval INTEGER NOT NULL DEFAULT 1, LastProjectPath TEXT NULL);
                INSERT INTO settings (Id, Theme, DefaultModel, Sandbox, Approval) VALUES (1, 'system', 'legacy-model', 1, 1);
                """;
            await command.ExecuteNonQueryAsync();
            command.CommandText = """
                INSERT INTO conversations (Id, Title, Model, CodexThreadId, CreatedAt, UpdatedAt, IsArchived)
                VALUES ('00000000-0000-0000-0000-000000000001', '旧会话', 'legacy-model', 'legacy-thread', '2026-01-01T00:00:00.0000000+00:00', '2026-01-01T00:00:00.0000000+00:00', 0)
                """;
            await command.ExecuteNonQueryAsync();
        }

        var services = new ServiceCollection();
        services.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Desktop:DatabasePath"] = dbPath }).Build());
        provider = services.BuildServiceProvider();
        var repository = provider.GetRequiredService<IWorkspaceRepository>();
        await repository.InitializeAsync();
        await repository.InitializeAsync();
        Assert(Directory.EnumerateFiles(root.FullName, "workspace.db.backup-v3-*.db").Any(), "旧数据库迁移前未生成备份");
        var conversation = (await repository.ListConversationsAsync()).Single();
        Assert(conversation.CodexThreadId == "legacy-thread", "旧 Codex thread 未保留");
        await using (var migrated = await provider.GetRequiredService<IDbContextFactory<DesktopDbContext>>().CreateDbContextAsync())
        {
            var columns = await migrated.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('conversations')").ToListAsync();
            Assert(columns.Contains("NativeSessionId") && columns.Contains("AgentKind"), "迁移未补齐会话身份列");
            var settingsColumns = await migrated.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('settings')").ToListAsync();
            Assert(settingsColumns.Contains("AgentWorkingDirectory") && settingsColumns.Contains("DefaultAgentKinds")
                && settingsColumns.Contains("DefaultWorkspaceMode") && settingsColumns.Contains("DefaultReasoningEffort"), "迁移未补齐公共默认值列");
            Assert((await migrated.Conversations.SingleAsync()).NativeSessionId == "legacy-thread", "旧 Codex thread 未回填原生会话标识");
            Assert(await migrated.AgentProfiles.AnyAsync() == false, "迁移不应创建虚假 Agent 配置");
            Assert(await migrated.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM pw_schema_versions WHERE Version = 3").SingleAsync() == 1, "迁移版本未幂等记录");
        }
    }
    finally
    {
        if (provider is not null) await provider.DisposeAsync();
        for (var attempt = 0; attempt < 5 && root.Exists; attempt++)
        {
            try { root.Delete(true); }
            catch (IOException) { GC.Collect(); GC.WaitForPendingFinalizers(); Thread.Sleep(50); }
        }
    }
});
await Run("运行持久化、事件去重与目录租约", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-run-store-");
    ServiceProvider? provider = null;
    try
    {
        var services = new ServiceCollection();
        services.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Desktop:DatabasePath"] = Path.Combine(root.FullName, "workspace.db")
        }).Build());
        provider = services.BuildServiceProvider();
        var repository = provider.GetRequiredService<IWorkspaceRepository>();
        await repository.InitializeAsync();
        var store = provider.GetRequiredService<IAgentPersistenceStore>();
        var conversation = await repository.CreateConversationAsync(root.FullName, "test-model");
        var runId = Guid.NewGuid();
        await store.SaveRunAsync(new AgentRunEntity
        {
            Id = runId,
            ConversationId = conversation.Id,
            AgentKind = "codex",
            WorkingDirectory = root.FullName,
            Status = "running",
            SnapshotJson = "{\"model\":\"test-model\"}",
            CreatedAt = DateTimeOffset.UtcNow
        });
        var evt = new AgentEventEntity { Id = Guid.NewGuid(), RunId = runId, ConversationId = conversation.Id, Sequence = 1, Kind = "text_delta", Text = "hello", CreatedAt = DateTimeOffset.UtcNow };
        await store.AppendEventAsync(evt);
        await store.AppendEventAsync(new AgentEventEntity { Id = Guid.NewGuid(), RunId = evt.RunId, ConversationId = evt.ConversationId, Sequence = evt.Sequence, Kind = evt.Kind, Text = evt.Text, CreatedAt = evt.CreatedAt });
        await store.UpdateRunAsync(runId, "succeeded", "hello", completedAt: DateTimeOffset.UtcNow);
        var saved = await store.GetRunAsync(runId);
        Assert(saved?.Status == "succeeded" && saved.PartialOutput == "hello", "Run 状态或部分输出未持久化");
        await using (var db = await provider.GetRequiredService<IDbContextFactory<DesktopDbContext>>().CreateDbContextAsync())
            Assert(await db.AgentEvents.CountAsync(x => x.RunId == runId) == 1, "重复事件未按 Run/序号去重");

        var child = Directory.CreateDirectory(Path.Combine(root.FullName, "child")).FullName;
        Assert(await store.TryAcquireWorkspaceLeaseAsync(root.FullName, "owner-a", runId.ToString(), TimeSpan.FromMinutes(2)), "首次目录租约获取失败");
        Assert(!await store.TryAcquireWorkspaceLeaseAsync(child, "owner-b", Guid.NewGuid().ToString(), TimeSpan.FromMinutes(2)), "父子目录冲突未拒绝");
        Assert(await store.TryAcquireWorkspaceLeaseAsync(root.FullName, "owner-a", runId.ToString(), TimeSpan.FromMinutes(2)), "同一持有者续租失败");
        await store.ReleaseWorkspaceLeaseAsync(root.FullName, "owner-a", runId.ToString());
        Assert(await store.TryAcquireWorkspaceLeaseAsync(child, "owner-b", Guid.NewGuid().ToString(), TimeSpan.FromMinutes(2)), "释放租约后未允许新目录租约");
        await store.ReleaseWorkspaceLeaseAsync(child, "owner-b");
        Assert(await store.TryAcquireWorkspaceLeaseAsync(root.FullName, "desktop-dead-owner", Guid.NewGuid().ToString(), TimeSpan.FromMinutes(2)), "旧桌面租约创建失败");
        Assert(await store.TryAcquireWorkspaceLeaseAsync(root.FullName, $"desktop-{Environment.ProcessId}-current", Guid.NewGuid().ToString(), TimeSpan.FromMinutes(2)),
            "新进程未自动清理旧桌面租约");
    }
    finally
    {
        if (provider is not null) await provider.DisposeAsync();
        try { root.Delete(true); } catch (IOException) { }
    }
});
await Run("桌面迁移模型商密钥并与 Web 按接入点共享", async () =>
{
    var oldStore = new TestCredentialStore();
    var webStore = new TestCredentialStore();
    var desktop = new DesktopProviderCredentialStore(webStore, oldStore);
    var provider = new ProviderProfile(Guid.NewGuid(), "测试", "https://a.invalid/v1", "alpha",
        "", 0, false, 0, 60, true, DateTimeOffset.UtcNow);
    await oldStore.SetAsync($"provider:{provider.Id}:api-key", "old-fixture");
    await desktop.ImportAsync([provider], []);
    Assert(await ProviderCredentials.ReadAsync(webStore, provider) == "old-fixture", "Web 缺少桌面接入点密钥");
    Assert(await oldStore.GetAsync($"provider:{provider.Id}:api-key") is null
        && await ProviderCredentials.ReadAsync(oldStore, provider) == "old-fixture", "旧版桌面端密钥未正确绑定到接入点");
    await ProviderCredentials.SaveAsync(webStore, provider, "web-fixture");
    await desktop.ImportAsync([provider], []);
    Assert(await ProviderCredentials.ReadAsync(desktop, provider) == "web-fixture", "迁移覆盖了已轮换的密钥");
    await ProviderCredentials.SaveAsync(desktop, provider, "new-fixture");
    Assert(await ProviderCredentials.ReadAsync(webStore, provider) == "new-fixture", "桌面保存没有同步到 Web");
    var changed = provider with { BaseUrl = "https://b.invalid/v1" };
    await desktop.ImportAsync([changed], []);
    Assert(await ProviderCredentials.ReadAsync(webStore, changed) is null, "不同接入点之间复用了密钥");
    await desktop.SetAsync("mcp:test", "local-fixture");
    Assert(await webStore.GetAsync("mcp:test") is null, "意外迁移了 MCP 凭据");
});
await Run("供应商模型列表与凭据隔离", async () =>
{
    var factory = new ModelListFixture();
    var result = await new ProviderConnectionTester(factory).ListModelsAsync("https://example.invalid/gateway/v1", null);
    Assert(factory.Path == "/gateway/v1/models", "模型列表请求丢失基础路径");
    Assert(result.Models?.SequenceEqual(["alpha", "vision"]) == true, "模型列表解析或去重失败");

    var store = new TestCredentialStore();
    var profile = new ProviderProfile(Guid.NewGuid(), "测试", "https://old.invalid/v1", "alpha", "", 0, true, 2, 600, true, DateTimeOffset.UtcNow);
    await store.SetAsync($"provider:{profile.Id}:api-key", "fixture");
    await ProviderCredentials.ScopeLegacyAsync(store, profile);
    Assert(await ProviderCredentials.ReadAsync(store, profile) == "fixture", "旧接入点凭据遗漏");
    Assert(await ProviderCredentials.ReadAsync(store, profile with { BaseUrl = "https://new.invalid/v1" }) is null, "凭据跨接入点复用");
});
await Run("Claude Anthropic Agent 使用精确模型直连", () =>
    VerifyClaudeMessagesAsync("GLM-5.4-Inner", ReasoningEffort.High, null));
foreach (var (effort, expected) in new[]
{
    (ReasoningEffort.Default, "high"), (ReasoningEffort.Low, "low"), (ReasoningEffort.High, "high"),
    (ReasoningEffort.ExtraHigh, "max"), (ReasoningEffort.Medium, "high")
})
{
    await Run($"Claude DeepSeek V4.1 {effort} 推理档位与工具回传", () =>
        VerifyClaudeMessagesAsync("deepseek-v4.1-flash", effort, expected));
}

await Run("自定义模型别名采用已保存的推理规则", () =>
    VerifyClaudeMessagesAsync("custom-alias", ReasoningEffort.ExtraHigh, "max", ReasoningMode.LevelsWithoutMedium));

static async Task VerifyClaudeMessagesAsync(string modelId, ReasoningEffort effort, string? expectedEffort,
    ReasoningMode mode = ReasoningMode.Auto)
{
    var root = Directory.CreateTempSubdirectory("pw-claude-direct-");
    var portProbe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    portProbe.Start();
    var port = ((System.Net.IPEndPoint)portProbe.LocalEndpoint).Port;
    portProbe.Stop();
    using var listener = new System.Net.HttpListener();
    listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    listener.Start();
    try
    {
        var vault = new TestCredentialStore();
        var services = new ServiceCollection();
        services.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Desktop:DatabasePath"] = Path.Combine(root.FullName, "workspace.db")
        }).Build());
        await using var serviceProvider = services.BuildServiceProvider();
        var repository = serviceProvider.GetRequiredService<IWorkspaceRepository>();
        await repository.InitializeAsync();
        var providerId = Guid.NewGuid();
        var baseUrl = $"http://127.0.0.1:{port}";
        var provider = new ProviderProfile(providerId, "回环 Anthropic", baseUrl, "catalog-first",
            "medium", 0, true, 2, 600, true, DateTimeOffset.UtcNow, [modelId],
            ReasoningModes: new Dictionary<string, ReasoningMode> { [modelId] = mode });
        await repository.SaveProviderAsync(provider);
        await ProviderCredentials.SaveAsync(vault, provider, "fixture-key");
        var profile = new AgentProviderProfile(Guid.NewGuid(), AgentKind.Claude, providerId,
            "回环 Claude", "https://stale.example.invalid", "legacy-model", "anthropic", true, DateTimeOffset.UtcNow,
            root.FullName, null, Approval: ApprovalPolicy.OnRequest);
        await repository.SaveAgentProviderAsync(profile);

        var conversation = await repository.CreateConversationAsync(root.FullName, modelId,
            agentKind: AgentKind.Claude, agentProfileId: profile.Id, modelProviderProfileId: providerId,
            workingDirectory: root.FullName);
        await repository.SaveMessageAsync(new(Guid.NewGuid(), conversation.Id, ConversationRole.User,
            "之前的问题", DateTimeOffset.UtcNow.AddMinutes(-2)));
        await repository.SaveMessageAsync(new(Guid.NewGuid(), conversation.Id, ConversationRole.Assistant,
            "之前的回答", DateTimeOffset.UtcNow.AddMinutes(-1)));
        await using var runtime = new MessagesDesktopRuntime(new MessagesRuntimeOptions(), repository, vault);
        await repository.SetCodexThreadAsync(conversation.Id, "legacy-native-session");
        conversation = (await repository.ListConversationsAsync()).Single(x => x.Id == conversation.Id);
        await using (var missingKey = new MessagesDesktopRuntime(new MessagesRuntimeOptions(), repository, new TestCredentialStore()))
            Assert(!(await missingKey.GetStatusAsync()).IsConfigured, "缺少 API Key 仍报告直连可用");
        await repository.SaveAgentProviderAsync(profile with { WireApi = "responses" });
        Assert(!(await runtime.GetStatusAsync()).IsConfigured, "非 Messages 协议仍报告直连可用");
        await repository.SaveAgentProviderAsync(profile);
        var session = await runtime.EnsureSessionAsync(conversation, root.FullName,
            turnOptions: new AgentTurnOptions(SandboxPolicy.WorkspaceWrite, ApprovalPolicy.Never, effort));
        Assert(session.CodexThreadId.StartsWith("direct:", StringComparison.Ordinal), "Anthropic 配置未选择直连路径");

        var restored = (await repository.ListConversationsAsync()).Single(x => x.Id == conversation.Id);
        Assert(restored.NativeSessionId == $"direct:{conversation.Id:N}" && restored.WorkingDirectory == root.FullName,
            "历史原生会话未转换为项目内的直连会话");
        var events = new List<AgentEvent>();
        var runTask = Task.Run(async () =>
        {
            await foreach (var item in runtime.RunTurnAsync(session, "Reply OK.",
                approveCommand: (_, _) => throw new InvalidOperationException("本轮选择从不，却仍请求审批。")))
                events.Add(item);
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var context = await listener.GetContextAsync().WaitAsync(timeout.Token);
        using (var reader = new StreamReader(context.Request.InputStream))
        using (var requestDocument = JsonDocument.Parse(await reader.ReadToEndAsync(timeout.Token)))
        {
            Assert(requestDocument.RootElement.GetProperty("model").GetString() == modelId,
                "Anthropic 直连请求丢失精确模型 ID");
            CheckEffort(requestDocument.RootElement);
            var historyMessages = requestDocument.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            Assert(historyMessages.Any(item => item.GetProperty("content").ValueKind == JsonValueKind.String
                    && item.GetProperty("content").GetString() == "之前的问题")
                && historyMessages.Any(item => item.GetProperty("content").ValueKind == JsonValueKind.String
                    && item.GetProperty("content").GetString() == "之前的回答"),
                "Claude 直连请求未携带同一会话历史");
            var toolNames = requestDocument.RootElement.GetProperty("tools").EnumerateArray()
                .Select(item => item.GetProperty("name").GetString()).ToArray();
            Assert(toolNames.Contains("write_file"), "Anthropic 请求未声明写文件工具");
        }
        var toolUseBody = """
            data: {"type":"message_start","message":{"id":"msg-tool","type":"message","role":"assistant","model":"GLM-5.4-Inner"}}
            data: {"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"tool-1","name":"write_file","input":{}}}
            data: {"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"{\"path\":\"tool-result.txt\",\"content\":\"created by Claude tool\"}"}}
            data: {"type":"content_block_stop","index":0}
            data: {"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"git-test","name":"run_command","input":{}}}
            data: {"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"command\":\"git --version\"}"}}
            data: {"type":"content_block_stop","index":1}
            data: {"type":"message_delta","delta":{"stop_reason":"tool_use"}}
            data: {"type":"message_stop"}
            data: [DONE]
            """;
        var responseBytes = System.Text.Encoding.UTF8.GetBytes(toolUseBody);
        context.Response.StatusCode = 200;
        context.Response.ContentType = "text/event-stream";
        context.Response.ContentLength64 = responseBytes.Length;
        await context.Response.OutputStream.WriteAsync(responseBytes, timeout.Token);
        context.Response.Close();

        var nextContextTask = listener.GetContextAsync();
        var nextCompleted = await Task.WhenAny(nextContextTask, runTask, Task.Delay(TimeSpan.FromSeconds(5), timeout.Token));
        if (nextCompleted == runTask && runTask.IsFaulted)
            throw runTask.Exception?.GetBaseException() ?? new InvalidOperationException("Claude 工具回合失败。");
        Assert(nextCompleted == nextContextTask, "Claude 工具结果回传前未发起第二轮请求。");
        var toolContext = await nextContextTask;
        using (var toolReader = new StreamReader(toolContext.Request.InputStream))
        using (var toolDocument = JsonDocument.Parse(await toolReader.ReadToEndAsync(timeout.Token)))
        {
            CheckEffort(toolDocument.RootElement);
            var messages = toolDocument.RootElement.GetProperty("messages");
            Assert(messages.GetRawText().Contains("git version ", StringComparison.Ordinal), "没有收到宿主 Git 的实际输出");
            Assert(messages.GetRawText().Contains("tool-result.txt", StringComparison.Ordinal),
                "Anthropic 工具结果未回传给模型");
        }
        var finalBody = "{\"id\":\"msg-final\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"GLM-5.4-Inner\",\"content\":[{\"type\":\"text\",\"text\":\"工具已完成\"}],\"stop_reason\":\"end_turn\"}";
        responseBytes = System.Text.Encoding.UTF8.GetBytes(finalBody);
        toolContext.Response.StatusCode = 200;
        toolContext.Response.ContentType = "application/json";
        toolContext.Response.ContentLength64 = responseBytes.Length;
        await toolContext.Response.OutputStream.WriteAsync(responseBytes, timeout.Token);
        toolContext.Response.Close();
        await runTask.WaitAsync(timeout.Token);
        Assert(events.Any(x => x.Kind == AgentEventKind.FileChange), "Anthropic 工具调用未产生文件变更事件");
        Assert(events.Any(x => x.Kind == AgentEventKind.TextDelta && x.Text == "工具已完成"), "Anthropic 直连未返回文本");
        Assert(events.Any(x => x.Kind == AgentEventKind.Completed), "Anthropic 直连未返回完成事件");
        var toolFailure = events.FirstOrDefault(x => x.Name == "tool_result")?.Details;
        Assert(File.Exists(Path.Combine(root.FullName, "tool-result.txt")),
            $"Anthropic 工具未写入工作区文件：{toolFailure}");
        Assert(await File.ReadAllTextAsync(Path.Combine(root.FullName, "tool-result.txt")) == "created by Claude tool",
            "Anthropic 工具写入内容错误");
    }
    finally
    {
        listener.Stop();
        for (var attempt = 0; ; attempt++)
        {
            try { root.Delete(true); break; }
            catch (IOException) when (attempt < 10)
            {
                SqliteConnection.ClearAllPools();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(50);
            }
        }
    }

    void CheckEffort(JsonElement request)
    {
        if (expectedEffort is null)
        {
            Assert(request.GetProperty("thinking").GetProperty("budget_tokens").GetInt32() == 4096,
                "GLM 未收到高推理预算");
            return;
        }
        Assert(request.GetProperty("output_config").GetProperty("effort").GetString() == expectedEffort
            && !request.TryGetProperty("thinking", out _), "DeepSeek 推理字段错误");
    }
}
await Run("同一模型能力跨协议生效且支持自定义模型", () =>
{
    foreach (var requested in new[] { ReasoningEffort.Medium, ReasoningEffort.Default, ReasoningEffort.High })
    {
        var auto = ModelReasoning.Resolve("org/DeepSeek-V4.1-flash", ReasoningMode.Auto, requested);
        var custom = ModelReasoning.Resolve("部署别名", ReasoningMode.LevelsWithoutMedium, requested);
        Assert(auto == custom && custom == new ModelReasoning("high", "high", null), "跨 Agent 档位不一致");
    }
    Assert(ModelReasoning.Resolve("custom", ReasoningMode.NamedLevels, ReasoningEffort.ExtraHigh)
        == new ModelReasoning("xhigh", "max", null), "极高档协议转换错误");
    Assert(ModelReasoning.Resolve("unknown", ReasoningMode.Auto, ReasoningEffort.Default)
        == new ModelReasoning(null, null, null), "未知模型默认应由服务端决定");
    Assert(ModelReasoning.Resolve("deepseek-v4.1-flash", ReasoningMode.ServiceDefault, ReasoningEffort.High)
        == new ModelReasoning(null, null, null), "模型商覆盖未优先");
    return Task.CompletedTask;
});
await Run("Codex 默认推理启用 thinking", () =>
{
    Assert(ModelReasoning.Resolve("GLM-5.4-Inner", ReasoningMode.Auto, ReasoningEffort.Default).ResponsesEffort == "medium",
        "Codex 默认推理不应转换为 none");
    Assert(ModelReasoning.Resolve("GLM-5.4-Inner", ReasoningMode.Auto, ReasoningEffort.High).ResponsesEffort == "high",
        "Codex 显式高推理级别映射错误");
    return Task.CompletedTask;
});
await Run("继承 Codex 第三方模型商配置且不写入明文", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-codex-config-");
    try
    {
        var path = Path.Combine(root.FullName, "config.toml");
        await File.WriteAllTextAsync(path, """
model_provider = "custom"
model = "vendor-model"
model_context_window = 120000
CODEX_CLI_PATH = 'C:\\Codex\\codex.exe'
[model_providers.custom]
name = "第三方网关"
base_url = "https://gateway.example.test/v1"
wire_api = "responses"
requires_openai_auth = true
experimental_bearer_token = "secret-fixture"
""");
        var imported = CodexUserConfig.TryLoad(path);
        Assert(imported is not null && imported.Name == "第三方网关" && imported.BaseUrl == "https://gateway.example.test/v1", "Codex provider 元数据导入失败");
        Assert(imported!.Model == "vendor-model" && imported.ContextWindow == 120000 && imported.ApiKey == "secret-fixture", "Codex provider 字段解析失败");
        Assert(CodexUserConfig.TryGetCliPath(path) == "C:\\Codex\\codex.exe", "旧 Codex CLI 路径未读取");
        var invalid = Path.Combine(root.FullName, "invalid.toml");
        await File.WriteAllTextAsync(invalid, "model_provider = \"custom\"\n[model_providers.custom]\nbase_url = \"https://gateway.example.test/v1?token=bad\"");
        Assert(CodexUserConfig.TryLoad(invalid) is null, "带查询参数的 provider 地址未拒绝");
    }
    finally { root.Delete(true); }
});
await Run("Codex 可执行文件跳过 Git LFS 指针", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-codex-discovery-");
    try
    {
        var pointer = Path.Combine(root.FullName, "codex-pointer.exe");
        var fallback = Path.Combine(root.FullName, "codex-real.exe");
        await File.WriteAllTextAsync(pointer, "version https://git-lfs.github.com/spec/v1\noid sha256:test\nsize 123\n");
        await File.WriteAllTextAsync(fallback, "MZ-fallback");
        var found = new CodexExecutableDiscovery(() => fallback).Find(pointer);
        Assert(!string.Equals(found, pointer, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(found), "Codex LFS 指针未回退到真实可执行文件");
    }
    finally { root.Delete(true); }
});
await Run("文件服务路径隔离", async () =>
{
    var root = Path.Combine(Path.GetTempPath(), "pw-file-tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); await File.WriteAllTextAsync(Path.Combine(root, "main.cs"), "class Main { }"); var service = new ProjectFileService(); var file = await service.ReadTextFileAsync(root, "main.cs"); Assert(file?.Preview?.Contains("class Main") == true, "文本文件读取失败"); var escape = await service.ReadTextFileAsync(root, "..\\outside.txt"); Assert(escape is null, "路径穿越未拒绝");
});
await Run("Direct 工作区与结果采用隔离", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-workspace-exec-");
    var source = root.CreateSubdirectory("source").FullName;
    var target = root.CreateSubdirectory("target").FullName;
    try
    {
        var service = new WorkspaceExecutionService();
        var direct = await service.PrepareAsync(new WorkspaceExecutionRequest(source, WorkspaceExecutionMode.Direct, Guid.NewGuid(), AgentKind.Codex));
        Assert(direct.Succeeded && direct.WorkingDirectory == Path.GetFullPath(source), "Direct 模式未保留实际项目目录");
        var overlap = await service.ValidateAdoptionAsync(source, source, default);
        Assert(!overlap.Succeeded, "结果采用未拒绝重叠目录");
        var isolated = await service.ValidateAdoptionAsync(source, target, default);
        Assert(isolated.Succeeded, "独立来源和目标目录被错误拒绝");
    }
    finally { root.Delete(true); }
});
await Run("同基准 Worktree 隔离与未提交修改保护", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-worktree-exec-");
    try
    {
        var project = root.CreateSubdirectory("project").FullName;
        Git(project, "init", "--quiet");
        await File.WriteAllTextAsync(Path.Combine(project, "main.cs"), "class Main { }\n");
        Git(project, "add", "--", ".");
        Git(project, "-c", "user.name=Desktop Test", "-c", "user.email=test@example.invalid",
            "-c", "commit.gpgsign=false", "-c", "core.hooksPath=.git/no-test-hooks", "commit", "--quiet", "-m", "base");
        var baseSha = RunGit(project, "rev-parse", "HEAD").Trim();

        var main = Path.Combine(project, "main.cs");
        var pending = Path.Combine(project, "pending.txt");
        await File.WriteAllTextAsync(main, "class Staged { }\n");
        Git(project, "add", "--", "main.cs");
        await File.WriteAllTextAsync(main, "class Working { }\n");
        await File.WriteAllTextAsync(pending, "未跟踪文件\n");
        var originalStatus = RunGit(project, "status", "--porcelain");

        var service = new WorkspaceExecutionService();
        var group = Guid.NewGuid();
        var codex = await service.PrepareAsync(new WorkspaceExecutionRequest(project, WorkspaceExecutionMode.Worktree, group, AgentKind.Codex));
        var claude = await service.PrepareAsync(new WorkspaceExecutionRequest(project, WorkspaceExecutionMode.Worktree, group, AgentKind.Claude, codex.BaseCommitSha));
        try
        {
            Assert(codex.Succeeded && claude.Succeeded, "Worktree 创建失败");
            Assert(codex.BaseCommitSha == baseSha && claude.BaseCommitSha == baseSha, "参与者未使用同一基准提交");
            Assert(!string.Equals(codex.WorkingDirectory, claude.WorkingDirectory, StringComparison.OrdinalIgnoreCase),
                "两个参与者共享了同一工作目录");
            Assert(codex.BranchName != claude.BranchName, "两个参与者共享了同一分支");
            Assert(RunGit(codex.WorkingDirectory, "rev-parse", "HEAD").Trim() == baseSha, "Worktree 未检出基准提交");

            await File.WriteAllTextAsync(Path.Combine(codex.WorkingDirectory, "main.cs"), "class Codex { }\n");
            Assert(Normalize(await File.ReadAllTextAsync(Path.Combine(claude.WorkingDirectory, "main.cs"))) == "class Main { }\n",
                "一个 Worktree 的修改影响了另一个");
            Assert(Normalize(await File.ReadAllTextAsync(main)) == "class Working { }\n", "主目录未暂存内容发生变化");
            Assert(RunGit(project, "show", ":main.cs").Trim() == "class Staged { }", "暂存区内容发生变化");
            Assert(Normalize(await File.ReadAllTextAsync(pending)) == "未跟踪文件\n", "主目录未跟踪文件发生变化");
            Assert(RunGit(project, "status", "--porcelain") == originalStatus, "主工作树状态发生变化");
            Assert(!File.Exists(Path.Combine(codex.WorkingDirectory, "pending.txt"))
                && !File.Exists(Path.Combine(claude.WorkingDirectory, "pending.txt")), "未跟踪文件被复制到独立工作树");
        }
        finally
        {
            if (codex.Succeeded) Git(project, "worktree", "remove", "--force", codex.WorkingDirectory);
            if (claude.Succeeded) Git(project, "worktree", "remove", "--force", claude.WorkingDirectory);
        }
    }
    finally
    {
        foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
        root.Delete(recursive: true);
    }
});
await Run("三目录并行执行与隔离", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-parallel-");
    try
    {
        var registry = new AgentRuntimeRegistry();
        var codex = new ProbeRuntime(AgentKind.Codex);
        var claude = new ProbeRuntime(AgentKind.Claude);
        registry.Register(AgentKind.Codex, codex);
        registry.Register(AgentKind.Claude, claude);
        await using var coordinator = new AgentRunCoordinator(registry, null, maxConcurrency: 3);

        var participants = new List<AgentParticipantRequest>();
        foreach (var kind in new[] { AgentKind.Codex, AgentKind.Claude })
        {
            var directory = root.CreateSubdirectory(kind.ToString().ToLowerInvariant()).FullName;
            var conversation = NewConversation(directory, kind);
            participants.Add(new AgentParticipantRequest(conversation.Id, kind, conversation, directory, $"prompt-{kind}"));
        }

        var dispatch = coordinator.Dispatch(new AgentDispatchRequest(participants, comparisonGroupId: Guid.NewGuid()));
        Assert(dispatch.Runs.Count == 2, "双 Agent 未生成两个独立 Run");
        Assert(dispatch.Runs.Select(x => x.RunId).Distinct().Count() == 2, "Run 身份重复");

        var collected = await Task.WhenAll(dispatch.Runs.Select(async handle =>
        {
            var text = new System.Text.StringBuilder();
            await foreach (var evt in handle.ReadEventsAsync())
                if (evt.Event is { Kind: AgentEventKind.TextDelta, Text: { } chunk }) text.Append(chunk);
            await handle.Completion;
            return (handle.Participant.AgentKind, Output: text.ToString(), handle.Snapshot);
        }));

        Assert(ProbeRuntime.MaxConcurrent >= 2, $"三个独立目录未实际并行，峰值并发为 {ProbeRuntime.MaxConcurrent}");
        foreach (var item in collected)
        {
            Assert(item.Output == $"out:{item.AgentKind}", $"{item.AgentKind} 的输出串联到其他引擎：{item.Output}");
            Assert(item.Snapshot.State == AgentRunState.Succeeded, $"{item.AgentKind} 未进入成功终态");
            Assert(item.Snapshot.AgentKind == item.AgentKind, "事件归属的引擎不正确");
        }
    }
    finally { root.Delete(true); }
});
await Run("SQLite 持久化不阻塞三 Agent 启动", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-parallel-persist-");
    ServiceProvider? services = null;
    try
    {
        var collection = new ServiceCollection();
        collection.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Desktop:DatabasePath"] = Path.Combine(root.FullName, "workspace.db")
        }).Build());
        services = collection.BuildServiceProvider();
        var repository = services.GetRequiredService<IWorkspaceRepository>();
        await repository.InitializeAsync();
        var store = services.GetRequiredService<IAgentPersistenceStore>();
        var registry = new AgentRuntimeRegistry();
        registry.Register(AgentKind.Codex, new ProbeRuntime(AgentKind.Codex));
        registry.Register(AgentKind.Claude, new ProbeRuntime(AgentKind.Claude));
        ProbeRuntime.ResetConcurrency();
        await using var coordinator = new AgentRunCoordinator(registry, store, maxConcurrency: 3);
        var participants = new[] { AgentKind.Codex, AgentKind.Claude }.Select(kind =>
        {
            var directory = root.CreateSubdirectory($"persist-{kind.ToString().ToLowerInvariant()}").FullName;
            var conversation = NewConversation(directory, kind);
            return new AgentParticipantRequest(conversation.Id, kind, conversation, directory, $"persist-{kind}");
        }).ToArray();

        var dispatch = coordinator.Dispatch(new AgentDispatchRequest(participants, comparisonGroupId: Guid.NewGuid()));
        await Task.WhenAll(dispatch.Runs.Select(x => x.Completion));
        Assert(ProbeRuntime.MaxConcurrent >= 2, $"SQLite 事件写入阻塞了并发启动，峰值并发为 {ProbeRuntime.MaxConcurrent}");
        Assert(dispatch.Runs.All(x => x.Snapshot.State == AgentRunState.Succeeded), "持久化并发 Run 未全部成功");
    }
    finally
    {
        if (services is not null) await services.DisposeAsync();
        try { root.Delete(true); } catch (IOException) { }
    }
});
await Run("停止单个 Run 不影响同组其他 Run", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-stop-");
    try
    {
        var registry = new AgentRuntimeRegistry();
        var stopped = new ProbeRuntime(AgentKind.Codex) { HoldUntilCancelled = true };
        var running = new ProbeRuntime(AgentKind.Claude);
        registry.Register(AgentKind.Codex, stopped);
        registry.Register(AgentKind.Claude, running);
        await using var coordinator = new AgentRunCoordinator(registry, null, maxConcurrency: 3);

        var stopDir = root.CreateSubdirectory("stop").FullName;
        var keepDir = root.CreateSubdirectory("keep").FullName;
        var stopConversation = NewConversation(stopDir, AgentKind.Codex);
        var keepConversation = NewConversation(keepDir, AgentKind.Claude);
        var group = Guid.NewGuid();
        var dispatch = coordinator.Dispatch(new AgentDispatchRequest(
        [
            new AgentParticipantRequest(stopConversation.Id, AgentKind.Codex, stopConversation, stopDir, "long"),
            new AgentParticipantRequest(keepConversation.Id, AgentKind.Claude, keepConversation, keepDir, "short")
        ], comparisonGroupId: group));

        var target = dispatch.Runs.Single(x => x.Participant.AgentKind == AgentKind.Codex);
        var other = dispatch.Runs.Single(x => x.Participant.AgentKind == AgentKind.Claude);
        await other.Completion;
        Assert(other.Snapshot.State == AgentRunState.Succeeded, "未被停止的 Run 没有正常完成");

        await coordinator.StopAsync(target.RunId);
        Assert(stopped.InterruptCount >= 1, "停止未调用引擎真实中断");
        Assert(target.Snapshot.State is AgentRunState.Cancelled or AgentRunState.StopUnconfirmed,
            $"停止后状态不正确：{target.Snapshot.State}");
        Assert(other.Snapshot.State == AgentRunState.Succeeded, "停止一个 Run 影响了同组其他 Run");
    }
    finally { root.Delete(true); }
});
await Run("父子目录写入租约串行化", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-lease-");
    try
    {
        var registry = new AgentRuntimeRegistry();
        var parent = new ProbeRuntime(AgentKind.Codex);
        var child = new ProbeRuntime(AgentKind.Claude);
        registry.Register(AgentKind.Codex, parent);
        registry.Register(AgentKind.Claude, child);
        await using var coordinator = new AgentRunCoordinator(registry, null, maxConcurrency: 3);

        var parentDir = root.CreateSubdirectory("repo").FullName;
        var childDir = Directory.CreateDirectory(Path.Combine(parentDir, "nested")).FullName;
        var first = NewConversation(parentDir, AgentKind.Codex);
        var second = NewConversation(childDir, AgentKind.Claude);
        ProbeRuntime.ResetConcurrency();
        var dispatch = coordinator.Dispatch(new AgentDispatchRequest(
        [
            new AgentParticipantRequest(first.Id, AgentKind.Codex, first, parentDir, "a"),
            new AgentParticipantRequest(second.Id, AgentKind.Claude, second, childDir, "b")
        ]));
        await Task.WhenAll(dispatch.Runs.Select(x => x.Completion));
        Assert(ProbeRuntime.MaxConcurrent == 1, $"父子目录未被租约串行化，峰值并发为 {ProbeRuntime.MaxConcurrent}");
        foreach (var handle in dispatch.Runs)
            Assert(handle.Snapshot.State == AgentRunState.Succeeded, "租约释放后 Run 未正常完成");
    }
    finally { root.Delete(true); }
});
await Run("多实例共享数据库时同目录互斥", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-multi-instance-");
    ServiceProvider? provider = null;
    try
    {
        var services = new ServiceCollection();
        services.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Desktop:DatabasePath"] = Path.Combine(root.FullName, "workspace.db")
        }).Build());
        provider = services.BuildServiceProvider();
        await provider.GetRequiredService<IWorkspaceRepository>().InitializeAsync();
        var store = provider.GetRequiredService<IAgentPersistenceStore>();
        var shared = root.CreateSubdirectory("shared").FullName;

        // 模拟两个桌面实例：各自拥有独立协调器，但共享同一 SQLite 租约表。
        var firstRegistry = new AgentRuntimeRegistry();
        firstRegistry.Register(AgentKind.Codex, new ProbeRuntime(AgentKind.Codex));
        var secondRegistry = new AgentRuntimeRegistry();
        secondRegistry.Register(AgentKind.Claude, new ProbeRuntime(AgentKind.Claude));
        await using var first = new AgentRunCoordinator(firstRegistry, store, maxConcurrency: 2);
        await using var second = new AgentRunCoordinator(secondRegistry, store, maxConcurrency: 2);

        ProbeRuntime.ResetConcurrency();
        var a = NewConversation(shared, AgentKind.Codex);
        var b = NewConversation(shared, AgentKind.Claude);
        var runA = first.Dispatch(new AgentDispatchRequest(
            [new AgentParticipantRequest(a.Id, AgentKind.Codex, a, shared, "a")])).Runs.Single();
        var runB = second.Dispatch(new AgentDispatchRequest(
            [new AgentParticipantRequest(b.Id, AgentKind.Claude, b, shared, "b")])).Runs.Single();

        await Task.WhenAll(runA.Completion, runB.Completion);
        Assert(ProbeRuntime.MaxConcurrent == 1,
            $"两个应用实例在同一目录并发写入，峰值并发为 {ProbeRuntime.MaxConcurrent}");
        Assert(runA.Snapshot.State == AgentRunState.Succeeded && runB.Snapshot.State == AgentRunState.Succeeded,
            "跨实例租约释放后 Run 未正常完成");

        var leftover = await store.TryAcquireWorkspaceLeaseAsync(shared, "audit-owner", null, TimeSpan.FromMinutes(1));
        Assert(leftover, "两个实例结束后租约未释放，后续请求被永久阻塞");
        await store.ReleaseWorkspaceLeaseAsync(shared, "audit-owner");
    }
    finally
    {
        if (provider is not null) await provider.DisposeAsync();
        for (var attempt = 0; ; attempt++)
        {
            try { root.Delete(true); break; }
            catch (IOException) when (attempt < 10)
            {
                SqliteConnection.ClearAllPools();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(50);
            }
        }
    }
});
await Run("附件类型与大小限制", () =>
{
    var text = AgentAttachment.Read("note.txt", "附件内容\n"u8.ToArray());
    Assert(text.Text == "附件内容\n", "UTF-8 附件正文读取失败");
    var png = AgentAttachment.Read("image.png", [137, 80, 78, 71, 13, 10, 26, 10, 0]);
    Assert(png.ImageMediaType == "image/png" && png.Image.Length == 9, "PNG 附件识别失败");
    AssertInvalidAttachment("bad.bin", [0, 3, 32]);
    AssertInvalidAttachment("bad.txt", [255, 254]);
    AssertInvalidAttachment("large.txt", new byte[AgentAttachment.MaxTextBytes + 1]);
    return Task.CompletedTask;
});
await Run("Git Diff 工作树与暂存区", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-diff-tests-");
    try
    {
        Git(root.FullName, "init", "--quiet");
        Directory.CreateDirectory(Path.Combine(root.FullName, "project"));
        var directory = Path.Combine(root.FullName, "project");
        var tracked = Path.Combine(directory, "原 文件.txt");
        await File.WriteAllTextAsync(tracked, "original\n");
        await File.WriteAllTextAsync(Path.Combine(directory, "old.txt"), "rename this file\n");
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "outside.txt"), "outside\n");
        Git(root.FullName, "add", "--", ".");
        Git(root.FullName, "-c", "user.name=Desktop Test", "-c", "user.email=test@example.invalid",
            "-c", "commit.gpgsign=false", "-c", "core.hooksPath=.git/no-test-hooks", "commit", "--quiet", "-m", "test");

        await File.WriteAllTextAsync(tracked, "staged\n");
        Git(directory, "add", "--", "原 文件.txt");
        await File.WriteAllTextAsync(tracked, "working\n");
        Git(directory, "mv", "--", "old.txt", "new.txt");
        await File.WriteAllTextAsync(Path.Combine(directory, "新 文件.txt"), "new file\n");
        await File.AppendAllTextAsync(Path.Combine(root.FullName, "outside.txt"), "changed\n");

        IProjectDiffService diff = new GitProjectDiffService();
        var changes = await diff.ListChangesAsync(directory);
        Assert(changes.Count == 4, "变更列表超出项目目录或遗漏文件");
        var staged = changes.Single(x => x.Scope == GitChangeScope.Staged && x.Path == "原 文件.txt");
        var unstaged = changes.Single(x => x.Scope == GitChangeScope.Unstaged);
        var untracked = changes.Single(x => x.Scope == GitChangeScope.Untracked);
        var renamed = changes.Single(x => x.OldPath == "old.txt");

        Assert((await diff.ReadPatchAsync(directory, staged)).Text.Contains("+staged"), "缺少已暂存差异");
        Assert((await diff.ReadPatchAsync(directory, unstaged)).Text.Contains("+working"), "缺少工作树差异");
        Assert((await diff.ReadPatchAsync(directory, untracked)).Text.Contains("+new file"), "缺少未跟踪文件内容");
        Assert((await diff.ReadPatchAsync(directory, renamed)).Text.Contains("rename from"), "缺少重命名信息");
    }
    finally
    {
        foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
            file.IsReadOnly = false;
        root.Delete(recursive: true);
    }
});
await Run("回复文件链接定位与路径隔离", async () =>
{
    var root = Directory.CreateTempSubdirectory("pw-file-link-tests-");
    try
    {
        var project = root.CreateSubdirectory("project").FullName;
        var path = Path.Combine(project, "sample file.cs");
        await File.WriteAllLinesAsync(path, Enumerable.Range(1, 240).Select(line => $"line {line}"));
        await File.WriteAllTextAsync(Path.Combine(root.FullName, "outside.txt"), "outside");

        var files = new ProjectFileService();
        var preview = await files.ReadLinkedFileAsync(project, "sample%20file.cs#L65-L72");
        Assert(preview.FocusLine == 65 && preview.Lines[65 - preview.StartLine] == "line 65", "相对链接行号未定位");
        var absolute = await files.ReadLinkedFileAsync(project, new Uri(path).AbsoluteUri + ":238:2");
        Assert(absolute.FocusLine == 238 && absolute.Lines[238 - absolute.StartLine] == "line 238", "file URI 行号未定位");
        try
        {
            await files.ReadLinkedFileAsync(project, "%2e%2e/outside.txt");
            throw new Exception("文件链接越界未拒绝");
        }
        catch (InvalidOperationException) { }
    }
    finally
    {
        root.Delete(recursive: true);
    }
});
await Run("SkillHub 评分分页、完整安装和重复选择", async () =>
{
    using var http = new SkillHubFixture();
    var home = Directory.CreateTempSubdirectory("pw-skills-");
    try
    {
        var hub = new SkillHubCatalog(http, home.FullName);
        var page = await hub.SearchAsync("文本 & 表格", 2, 20, default);
        Assert(page.Total == 21 && page.Items.Single().Description == "中文说明", "目录映射失败");
        Assert(http.Url!.Query.Contains("sortBy=score&order=desc") && http.Url.Query.Contains("page=2") &&
            http.Url.Query.Contains("%26"), "分页、评分或搜索编码错误");
        var entry = page.Items.Single();
        var installed = await hub.InstallAsync(entry, default);
        Assert(http.Url.Query.Contains("namespace=writer") && http.Url.Query.Contains("version=1.0"), "下载身份不完整");
        Assert(installed.Name == "fixture" && File.Exists(Path.Combine(installed.Directory, "references", "example.txt")), "技能包缺少资源");
        var again = await hub.InstallAsync(entry, default);
        Assert(again == installed && http.Downloads == 1 && hub.IsInstalled(entry), "重复选择技能未复用安装目录");
    }
    finally { home.Delete(true); }
});
await Run("SkillHub 损坏技能包不留下部分安装", async () =>
{
    using var http = new SkillHubFixture { InvalidPackage = true };
    var home = Directory.CreateTempSubdirectory("pw-skills-");
    try
    {
        var hub = new SkillHubCatalog(http, home.FullName);
        var item = new HubSkill("fixture", "writer", "技能", "", "1.0", 99);
        try { await hub.InstallAsync(item, default); throw new Exception("接受了非法文件名"); }
        catch (InvalidDataException) { }
        Assert(!hub.IsInstalled(item), "失败时存在部分安装");
        http.InvalidPackage = false;
        await hub.InstallAsync(item, default);
        Assert(hub.IsInstalled(item), "重试安装失败");
    }
    finally { home.Delete(true); }
});

await Run("MCP 签名地址迁移、重新保存及凭据隔离", async () =>
{
    var directory = Directory.CreateTempSubdirectory("pw-mcp-");
    var services = new ServiceCollection();
    var vault = new TestCredentialStore();
    services.AddSingleton<ISecureCredentialStore>(vault);
    services.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
        ["Desktop:DatabasePath"] = Path.Combine(directory.FullName, "workspace.db")
    }).Build());
    await using var provider = services.BuildServiceProvider();
    var repository = provider.GetRequiredService<IWorkspaceRepository>();
    var factory = provider.GetRequiredService<IDbContextFactory<DesktopDbContext>>();
    await repository.InitializeAsync();
    var serverId = Guid.NewGuid();
    const string signed = "https://example.test/mcp?apikey=test-value";
    await using (var db = await factory.CreateDbContextAsync())
    {
        db.McpServers.Add(new McpServerEntity { Id = serverId, Name = "测试", Transport = "http", Enabled = true,
            Endpoint = signed, UpdatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
    }
    await repository.InitializeAsync();
    var row = (await repository.ListMcpServersAsync()).Single();
    Assert(!row.Endpoint.Contains("test-value") && !McpEndpoints.Display(row.Endpoint).Contains("test-value"), "签名参数仍在普通存储或界面");
    Assert((await McpEndpoints.ResolveAsync(row, vault, default)).AbsoluteUri == signed, "旧地址迁移丢失");
    await repository.SaveMcpServerAsync(row with { Name = "新名称" });
    var renamed = (await repository.ListMcpServersAsync()).Single();
    Assert((await McpEndpoints.ResolveAsync(renamed, vault, default)).AbsoluteUri == signed, "修改名称丢失凭据");
    await repository.SaveMcpServerAsync(row with { Endpoint = signed + "2" });
    var replaced = (await repository.ListMcpServersAsync()).Single();
    Assert((await McpEndpoints.ResolveAsync(replaced, vault, default)).AbsoluteUri == signed + "2", "更新签名失败");
    try
    {
        await McpEndpoints.ResolveAsync(replaced with { Endpoint = replaced.Endpoint.Replace("example.test", "other.test") }, vault, default);
        throw new Exception("凭据被复用于其他接入点");
    }
    catch (InvalidOperationException) { }
});

Console.WriteLine(failures.Count == 0 ? $"PASS: {passed}/{passed}" : $"FAIL: {passed} passed, {failures.Count} failed"); if (failures.Count > 0) { foreach (var failure in failures) Console.Error.WriteLine(failure); Environment.ExitCode = 1; }

async Task Run(string name, Func<Task> test) { try { await test(); passed++; Console.WriteLine($"PASS: {name}"); } catch (Exception ex) { failures.Add($"FAIL: {name}: {ex.Message}"); } }
static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
static void AssertInvalidAttachment(string name, byte[] bytes)
{
    try
    {
        AgentAttachment.Read(name, bytes);
    }
    catch (InvalidDataException)
    {
        return;
    }
    throw new InvalidOperationException($"无效附件未被拒绝：{name}");
}

static ConversationRecord NewConversation(string directory, AgentKind kind) => new(
    Guid.NewGuid(), "测试会话", directory, null, "probe-model", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
    false, kind, null, null, null, directory);
static string Normalize(string value) => value.Replace("\r\n", "\n");
static string RunGit(string path, params string[] arguments)
{
    var start = new ProcessStartInfo("git")
    {
        WorkingDirectory = path,
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动测试 Git 进程");
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0) throw new InvalidOperationException($"Git 命令失败：{string.Join(' ', arguments)}");
    return output;
}
static void Git(string path, params string[] arguments)
{
    var start = new ProcessStartInfo("git") { WorkingDirectory = path, UseShellExecute = false, CreateNoWindow = true };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动测试 Git 进程");
    process.WaitForExit();
    Assert(process.ExitCode == 0, "创建测试 Git 仓库失败");
}

sealed class ModelListFixture : HttpMessageHandler, IHttpClientFactory
{
    public string? Path { get; private set; }
    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Path = request.RequestUri?.AbsolutePath;
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"data":[{"id":"vision"},{"id":"alpha"},{"id":"alpha"},{"id":2}]}""")
        });
    }
}

sealed class TestCredentialStore : ISecureCredentialStore
{
    private readonly Dictionary<string, string> values = [];
    public Task<string?> GetAsync(string name, CancellationToken ct = default) => Task.FromResult(values.GetValueOrDefault(name));
    public Task SetAsync(string name, string value, CancellationToken ct = default)
    {
        values[name] = value;
        return Task.CompletedTask;
    }
    public Task RemoveAsync(string name, CancellationToken ct = default)
    {
        values.Remove(name);
        return Task.CompletedTask;
    }
}

sealed class ProbeRuntime(AgentKind kind) : IAgentRuntime
{
    private static int current;
    private static int peak;

    public static int MaxConcurrent => Volatile.Read(ref peak);
    public static void ResetConcurrency() { Volatile.Write(ref current, 0); Volatile.Write(ref peak, 0); }

    public AgentKind Kind { get; } = kind;
    public bool HoldUntilCancelled { get; init; }
    public int InterruptCount => Volatile.Read(ref interrupts);
    private int interrupts;
    private readonly CancellationTokenSource interrupted = new();

    public Task ConfigureAsync(string? executablePath, string? defaultModel, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<AgentSession> EnsureSessionAsync(ConversationRecord conversation, string workingDirectory,
        CancellationToken cancellationToken = default, AgentTurnOptions? turnOptions = null) =>
        Task.FromResult(new AgentSession(conversation.Id, $"probe-{Kind}-{conversation.Id:N}", workingDirectory, conversation.Model, turnOptions));

    public async IAsyncEnumerable<AgentEvent> RunTurnAsync(AgentSession session, string prompt,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default,
        Func<AgentCommandApproval, CancellationToken, Task<bool>>? approveCommand = null,
        IReadOnlyList<AgentAttachment>? attachments = null, SkillInfo? skill = null,
        Func<AgentUserInputRequest, CancellationToken, Task<string?>>? requestUserInput = null)
    {
        var running = Interlocked.Increment(ref current);
        int observed;
        do { observed = Volatile.Read(ref peak); }
        while (running > observed && Interlocked.CompareExchange(ref peak, running, observed) != observed);
        try
        {
            yield return new AgentEvent(AgentEventKind.Status, $"{Kind} 启动");
            if (HoldUntilCancelled)
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, interrupted.Token);
                try { await Task.Delay(Timeout.InfiniteTimeSpan, linked.Token); }
                catch (OperationCanceledException) { }
                cancellationToken.ThrowIfCancellationRequested();
                yield break;
            }

            // 给调度器留出重叠窗口，使真正的并行与串行差异可观测。
            await Task.Delay(200, cancellationToken);
            yield return new AgentEvent(AgentEventKind.TextDelta, $"out:{Kind}");
            yield return new AgentEvent(AgentEventKind.Completed, "完成", IsComplete: true);
        }
        finally { Interlocked.Decrement(ref current); }
    }

    public Task InterruptAsync(AgentSession session, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref interrupts);
        interrupted.Cancel();
        return Task.CompletedTask;
    }

    public Task<RuntimeStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new RuntimeStatus(true, false, Kind.ToString(), "probe", "就绪"));
    public Task<string> TestMcpAsync(McpServerRecord server, CancellationToken cancellationToken = default) =>
        Task.FromResult("probe");
    public Task<NativeCommandResult> CompactAsync(AgentSession session, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "probe"));
    public Task<NativeCommandResult> GetGoalAsync(AgentSession session, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "probe"));
    public Task<NativeCommandResult> SetGoalAsync(AgentSession session, string objective, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "probe"));
    public Task<NativeCommandResult> SetGoalStatusAsync(AgentSession session, bool paused, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "probe"));
    public Task<NativeCommandResult> ClearGoalAsync(AgentSession session, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "probe"));
    public Task<NativeCommandResult> ReloadMcpAsync(AgentSession session, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "probe"));

    public ValueTask DisposeAsync()
    {
        interrupted.Dispose();
        return ValueTask.CompletedTask;
    }
}
