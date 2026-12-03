using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Infrastructure;

public sealed class WorkspaceRepository(IDbContextFactory<DesktopDbContext> factory, ISecureCredentialStore? credentials = null) : IWorkspaceRepository
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS provider_model_catalogs (
                ProviderId TEXT NOT NULL PRIMARY KEY REFERENCES providers(Id) ON DELETE CASCADE,
                ModelsJson TEXT NOT NULL
            )
            """, cancellationToken);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS provider_model_aliases (
                ProviderId TEXT NOT NULL PRIMARY KEY REFERENCES providers(Id) ON DELETE CASCADE,
                AliasesJson TEXT NOT NULL
            )
            """, cancellationToken);
        if (!await db.Settings.AnyAsync(cancellationToken)) db.Settings.Add(new SettingsEntity { Id = 1 });
        foreach (var server in await db.McpServers.Where(s => s.Transport != "stdio" && s.Endpoint.Contains("?")).ToListAsync(cancellationToken))
        {
            if (McpEndpoints.HasQuery(server.Endpoint))
                server.Endpoint = await McpEndpoints.ProtectAsync(server.Id, server.Endpoint, credentials, cancellationToken);
        }
        if (!await db.Providers.AnyAsync(cancellationToken)) db.Providers.Add(new ProviderEntity { Id = Guid.NewGuid(), Name = "默认 Provider", BaseUrl = "https://api.openai.com/v1", Model = "gpt-5.1-codex", IsDefault = true, UpdatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
    }
    public async Task<IReadOnlyList<ProjectRecord>> ListProjectsAsync(CancellationToken ct = default) => await (await factory.CreateDbContextAsync(ct)).Projects.AsNoTracking().OrderByDescending(x => x.Id).Select(x => new ProjectRecord(x.Id, x.Name, x.Path, x.LastOpenedAt, x.IsFavorite)).ToListAsync(ct);
    public async Task<ProjectRecord> UpsertProjectAsync(string path, string? name = null, CancellationToken ct = default)
    {
        var full = Path.GetFullPath(path); Directory.Exists(full).ShouldBeTrue("项目目录不存在");
        await using var db = await factory.CreateDbContextAsync(ct); var entity = await db.Projects.FirstOrDefaultAsync(x => x.Path == full, ct);
        if (entity is null) { entity = new ProjectEntity { Id = Guid.NewGuid(), Path = full }; db.Projects.Add(entity); }
        entity.Name = string.IsNullOrWhiteSpace(name) ? new DirectoryInfo(full).Name : name.Trim(); entity.LastOpenedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct);
        return new(entity.Id, entity.Name, entity.Path, entity.LastOpenedAt, entity.IsFavorite);
    }
    public async Task RemoveProjectAsync(Guid id, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var p = await db.Projects.FindAsync([id], ct); if (p is not null) { db.Projects.Remove(p); await db.SaveChangesAsync(ct); } }
    public async Task<IReadOnlyList<ConversationRecord>> ListConversationsAsync(string? search = null, CancellationToken ct = default)
    { await using var db = await factory.CreateDbContextAsync(ct); var q = db.Conversations.AsNoTracking().Where(x => !x.IsArchived); if (!string.IsNullOrWhiteSpace(search)) q = q.Where(x => x.Title.Contains(search)); return await q.OrderByDescending(x => x.Id).Select(x => new ConversationRecord(x.Id, x.Title, x.ProjectPath, x.CodexThreadId, x.Model, x.CreatedAt, x.UpdatedAt, x.IsArchived)).ToListAsync(ct); }
    public async Task<ConversationRecord> CreateConversationAsync(string? projectPath, string model, CancellationToken ct = default)
    { await using var db = await factory.CreateDbContextAsync(ct); var now = DateTimeOffset.UtcNow; var e = new ConversationEntity { Id = Guid.NewGuid(), Title = "新建对话", ProjectPath = projectPath, Model = model, CreatedAt = now, UpdatedAt = now }; db.Conversations.Add(e); await db.SaveChangesAsync(ct); return new(e.Id, e.Title, e.ProjectPath, e.CodexThreadId, e.Model, e.CreatedAt, e.UpdatedAt, false); }
    public async Task DeleteConversationAsync(Guid id, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var messages = await db.Messages.Where(x => x.ConversationId == id).ToListAsync(ct); if (messages.Count > 0) db.Messages.RemoveRange(messages); var conversation = await db.Conversations.FindAsync([id], ct); if (conversation is not null) db.Conversations.Remove(conversation); await db.SaveChangesAsync(ct); }
    public async Task RenameConversationAsync(Guid id, string title, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var e = await db.Conversations.FindAsync([id], ct) ?? throw new KeyNotFoundException(); e.Title = title.Trim(); e.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); }
    public async Task SaveMessageAsync(ConversationMessage message, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); db.Messages.Add(new MessageEntity { Id = message.Id, ConversationId = message.ConversationId, Role = (int)message.Role, Content = message.Content, CreatedAt = message.CreatedAt, EventType = message.EventType, MetadataJson = message.MetadataJson }); var c = await db.Conversations.FindAsync([message.ConversationId], ct); if (c is not null) c.UpdatedAt = message.CreatedAt; await db.SaveChangesAsync(ct); }
    public async Task<IReadOnlyList<ConversationMessage>> ListMessagesAsync(Guid id, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var rows = await db.Messages.AsNoTracking().Where(x => x.ConversationId == id).Select(x => new ConversationMessage(x.Id, x.ConversationId, (ConversationRole)x.Role, x.Content, x.CreatedAt, x.EventType, x.MetadataJson)).ToListAsync(ct); return rows.OrderBy(x => x.CreatedAt).ToArray(); }
    public async Task SetCodexThreadAsync(Guid id, string threadId, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var e = await db.Conversations.FindAsync([id], ct) ?? throw new KeyNotFoundException(); e.CodexThreadId = threadId; e.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); }
    public async Task<IReadOnlyList<ProviderProfile>> ListProvidersAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await (from provider in db.Providers.AsNoTracking()
                          join catalog in db.ProviderModels.AsNoTracking() on provider.Id equals catalog.ProviderId into catalogs
                          from catalog in catalogs.DefaultIfEmpty()
                          orderby provider.IsDefault descending, provider.Name
                          select new
                          {
                              Provider = provider,
                              ModelsJson = catalog == null ? null : catalog.ModelsJson,
                              AliasesJson = db.ProviderAliases.Where(alias => alias.ProviderId == provider.Id)
                                  .Select(alias => alias.AliasesJson).FirstOrDefault()
                          }).ToListAsync(ct);
        return rows.Select(row =>
        {
            var p = row.Provider;
            return new ProviderProfile(p.Id, p.Name, p.BaseUrl, p.Model, p.ReasoningEffort, p.ContextWindow,
                p.AutoCompact, p.RetryCount, p.IdleTimeoutSeconds, p.IsDefault, p.UpdatedAt,
                row.ModelsJson is null ? null : JsonSerializer.Deserialize<string[]>(row.ModelsJson),
                row.AliasesJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(row.AliasesJson));
        }).ToArray();
    }

    public async Task SaveProviderAsync(ProviderProfile provider, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (provider.IsDefault)
            await db.Providers.Where(x => x.Id != provider.Id && x.IsDefault)
                .ExecuteUpdateAsync(x => x.SetProperty(v => v.IsDefault, false), ct);

        var entity = await db.Providers.FindAsync([provider.Id], ct) ?? new ProviderEntity { Id = provider.Id };
        entity.Name = provider.Name;
        entity.BaseUrl = provider.BaseUrl;
        entity.Model = provider.Model;
        entity.ReasoningEffort = provider.ReasoningEffort;
        entity.ContextWindow = provider.ContextWindow;
        entity.AutoCompact = provider.AutoCompact;
        entity.RetryCount = provider.RetryCount;
        entity.IdleTimeoutSeconds = provider.IdleTimeoutSeconds;
        entity.IsDefault = provider.IsDefault;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        if (db.Entry(entity).State == EntityState.Detached) db.Providers.Add(entity);

        if (provider.Models is not null)
        {
            var catalog = await db.ProviderModels.FindAsync([provider.Id], ct);
            if (catalog is null)
            {
                catalog = new ProviderModelCatalog { ProviderId = provider.Id };
                db.ProviderModels.Add(catalog);
            }
            catalog.ModelsJson = JsonSerializer.Serialize(provider.AvailableModels);
        }

        if (provider.ModelAliases is not null)
        {
            var aliases = await db.ProviderAliases.FindAsync([provider.Id], ct);
            if (aliases is null)
            {
                aliases = new ProviderModelAliases { ProviderId = provider.Id };
                db.ProviderAliases.Add(aliases);
            }
            aliases.AliasesJson = JsonSerializer.Serialize(provider.ModelAliases);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
    public async Task DeleteProviderAsync(Guid id, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var e = await db.Providers.FindAsync([id], ct); if (e is not null) { db.Providers.Remove(e); await db.SaveChangesAsync(ct); } }
    public async Task<AppSettings> GetSettingsAsync(CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var x = await db.Settings.FindAsync([1], ct) ?? new SettingsEntity(); return new(x.Theme, x.CodexExecutablePath, x.DefaultModel, (SandboxPolicy)x.Sandbox, (ApprovalPolicy)x.Approval, x.LastProjectPath); }
    public async Task SaveSettingsAsync(AppSettings s, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var x = await db.Settings.FindAsync([1], ct) ?? new SettingsEntity { Id = 1 }; x.Theme = s.Theme; x.CodexExecutablePath = s.CodexExecutablePath; x.DefaultModel = s.DefaultModel; x.Sandbox = (int)s.Sandbox; x.Approval = (int)s.Approval; x.LastProjectPath = s.LastProjectPath; if (db.Entry(x).State == EntityState.Detached) db.Settings.Add(x); await db.SaveChangesAsync(ct); }
    public async Task<IReadOnlyList<McpServerRecord>> ListMcpServersAsync(CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); return await db.McpServers.AsNoTracking().OrderBy(x => x.Name).Select(x => new McpServerRecord(x.Id, x.Name, x.Transport, x.Endpoint, x.Enabled, x.CredentialReference, x.UpdatedAt)).ToListAsync(ct); }
    public async Task SaveMcpServerAsync(McpServerRecord s, CancellationToken ct = default)
    {
        var endpoint = McpEndpoints.IsHttp(s.Transport)
            ? await McpEndpoints.ProtectAsync(s.Id, s.Endpoint, credentials, ct) : s.Endpoint;
        await using var db = await factory.CreateDbContextAsync(ct);
        var x = await db.McpServers.FindAsync([s.Id], ct) ?? new McpServerEntity { Id = s.Id };
        x.Name = s.Name; x.Transport = s.Transport; x.Endpoint = endpoint;
        x.Enabled = s.Enabled; x.CredentialReference = s.CredentialReference; x.UpdatedAt = DateTimeOffset.UtcNow;
        if (db.Entry(x).State == EntityState.Detached) db.McpServers.Add(x);
        await db.SaveChangesAsync(ct);
    }
}

internal static class DirectoryValidation { public static void ShouldBeTrue(this bool value, string message) { if (!value) throw new DirectoryNotFoundException(message); } }

public static class InfrastructureRegistration
{
    public static IServiceCollection AddDesktopInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ParaWorkspace.Desktop"); Directory.CreateDirectory(dataDir);
        var dbPath = configuration["Desktop:DatabasePath"] ?? Path.Combine(dataDir, "workspace.db");
        services.AddPooledDbContextFactory<DesktopDbContext>(o => o.UseSqlite($"Data Source={dbPath};Cache=Shared"));
        services.AddSingleton<IWorkspaceRepository, WorkspaceRepository>();
        services.AddSingleton<IProjectFileService, ProjectFileService>();
        services.AddSingleton<IProjectDiffService, GitProjectDiffService>();
        services.AddSingleton<ISkillsCatalog, SkillsCatalog>();
        services.AddHttpClient("skillhub", client =>
        {
            client.BaseAddress = new Uri("https://api.skillhub.cn/");
            client.Timeout = TimeSpan.FromSeconds(45);
            client.MaxResponseContentBufferSize = 32 * 1024 * 1024;
        });
        services.AddSingleton<ISkillHubCatalog>(provider =>
            new SkillHubCatalog(provider.GetRequiredService<IHttpClientFactory>(), DesktopCodexPaths.Home));
        services.AddHttpClient("provider-test", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(20);
            client.MaxResponseContentBufferSize = 2 * 1024 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddSingleton<IProviderConnectionTester, ProviderConnectionTester>();
        return services;
    }
}
