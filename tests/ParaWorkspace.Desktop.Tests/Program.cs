using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using ParaWorkspace.Desktop.Core;
using ParaWorkspace.Desktop.Infrastructure;

var failures = new List<string>();
await Run("SQLite 初始化与重启恢复", async () =>
{
    var root = Path.Combine(Path.GetTempPath(), "pw-desktop-tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    var dbPath = Path.Combine(root, "workspace.db"); var services = new ServiceCollection(); services.AddDesktopInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Desktop:DatabasePath"] = dbPath }).Build()); await using var provider = services.BuildServiceProvider(); var repo = provider.GetRequiredService<IWorkspaceRepository>(); await repo.InitializeAsync();
    var project = await repo.UpsertProjectAsync(root, "测试项目"); var conversation = await repo.CreateConversationAsync(project.Path, "gpt-test"); await repo.SaveMessageAsync(new(Guid.NewGuid(), conversation.Id, ConversationRole.User, "hello", DateTimeOffset.UtcNow)); await repo.SetCodexThreadAsync(conversation.Id, "thread-test");
    var settings = await repo.GetSettingsAsync(); await repo.SaveSettingsAsync(settings with { DefaultModel = "gpt-test-2" });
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
        ModelAliases = new Dictionary<string, string> { ["second"] = "日常模型" }
    };
    await restarted.SaveProviderAsync(second);
    var switched = (await repo.ListProvidersAsync()).Single(x => x.IsDefault);
    Assert(switched.Id == second.Id && switched.AvailableModels.SequenceEqual(["second", "vision"]), "当前供应商或模型列表未持久化");
    Assert(switched.Model == "second" && switched.DisplayModel("second") == "日常模型", "模型 ID 或显示名称未正确恢复");
    Assert(switched.DisplayModel("vision") == "vision", "无映射的模型未使用原 ID");
    await restarted.SaveProviderAsync(switched with { ModelAliases = new Dictionary<string, string>() });
    Assert((await repo.ListProvidersAsync()).Single(x => x.IsDefault).DisplayModel("second") == "second", "清空显示名称后未回退到模型 ID");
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
await Run("文件服务路径隔离", async () =>
{
    var root = Path.Combine(Path.GetTempPath(), "pw-file-tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); await File.WriteAllTextAsync(Path.Combine(root, "main.cs"), "class Main { }"); var service = new ProjectFileService(); var file = await service.ReadTextFileAsync(root, "main.cs"); Assert(file?.Preview?.Contains("class Main") == true, "文本文件读取失败"); var escape = await service.ReadTextFileAsync(root, "..\\outside.txt"); Assert(escape is null, "路径穿越未拒绝");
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

Console.WriteLine(failures.Count == 0 ? "PASS: 9/9" : $"FAIL: {failures.Count}"); if (failures.Count > 0) { foreach (var failure in failures) Console.Error.WriteLine(failure); Environment.ExitCode = 1; }

async Task Run(string name, Func<Task> test) { try { await test(); Console.WriteLine($"PASS: {name}"); } catch (Exception ex) { failures.Add($"FAIL: {name}: {ex.Message}"); } }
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
