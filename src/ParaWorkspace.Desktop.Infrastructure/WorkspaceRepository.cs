using System.Text.Json;
using System.Data.Common;
using Microsoft.Data.Sqlite;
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
        await DesktopSchemaMigrations.ApplyAsync(db, cancellationToken);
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
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS provider_model_reasoning (
                ProviderId TEXT NOT NULL PRIMARY KEY REFERENCES providers(Id) ON DELETE CASCADE,
                ModesJson TEXT NOT NULL
            )
            """, cancellationToken);
        var settings = await db.Settings.FindAsync([1], cancellationToken);
        if (settings is null)
        {
            settings = new SettingsEntity { Id = 1 };
            db.Settings.Add(settings);
        }
        else if (!string.IsNullOrWhiteSpace(settings.AgentWorkingDirectory))
        {
            settings.AgentWorkingDirectory = InitializeWorkingDirectory(settings.AgentWorkingDirectory);
        }
        foreach (var profile in await db.AgentProfiles.Where(x => x.WorkingDirectory != null && x.WorkingDirectory != "").ToListAsync(cancellationToken))
            profile.WorkingDirectory = InitializeWorkingDirectory(profile.WorkingDirectory);
        foreach (var server in await db.McpServers.Where(s => s.Transport != "stdio" && s.Endpoint.Contains("?")).ToListAsync(cancellationToken))
        {
            if (McpEndpoints.HasQuery(server.Endpoint))
                server.Endpoint = await McpEndpoints.ProtectAsync(server.Id, server.Endpoint, credentials, cancellationToken);
        }
        if (!await db.Providers.AnyAsync(cancellationToken)) db.Providers.Add(new ProviderEntity { Id = Guid.NewGuid(), Name = "默认 Provider", BaseUrl = "https://api.openai.com/v1", Model = "gpt-5.1-codex", IsDefault = true, UpdatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        if (credentials is DesktopProviderCredentialStore desktopStore)
            await desktopStore.ImportAsync(await ListProvidersAsync(cancellationToken),
                await ListAgentProvidersAsync(cancellationToken), cancellationToken);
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
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var q = db.Conversations.AsNoTracking().Where(x => !x.IsArchived);
        if (!string.IsNullOrWhiteSpace(search)) q = q.Where(x => x.Title.Contains(search));
        var rows = await q.OrderByDescending(x => x.Id).ToListAsync(ct);
        return rows.Select(ToConversationRecord).ToArray();
    }
    public async Task<ConversationRecord> CreateConversationAsync(string? projectPath, string model, CancellationToken ct = default,
        AgentKind agentKind = AgentKind.Codex, Guid? agentProfileId = null, Guid? modelProviderProfileId = null,
        WorkspaceExecutionMode isolationMode = WorkspaceExecutionMode.Direct, string? workingDirectory = null)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var e = new ConversationEntity
        {
            Id = Guid.NewGuid(), Title = "新建对话", ProjectPath = projectPath, Model = model,
            AgentKind = agentKind.ToString().ToLowerInvariant(), AgentProfileId = agentProfileId,
            ModelProviderProfileId = modelProviderProfileId,
            WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory)
                ? projectPath
                : InitializeWorkingDirectory(workingDirectory),
            IsolationMode = isolationMode.ToString().ToLowerInvariant(), CreatedAt = now, UpdatedAt = now
        };
        db.Conversations.Add(e); await db.SaveChangesAsync(ct); return ToConversationRecord(e);
    }
    public async Task DeleteConversationAsync(Guid id, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var messages = await db.Messages.Where(x => x.ConversationId == id).ToListAsync(ct); if (messages.Count > 0) db.Messages.RemoveRange(messages); var conversation = await db.Conversations.FindAsync([id], ct); if (conversation is not null) db.Conversations.Remove(conversation); await db.SaveChangesAsync(ct); }
    public async Task RenameConversationAsync(Guid id, string title, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var e = await db.Conversations.FindAsync([id], ct) ?? throw new KeyNotFoundException(); e.Title = title.Trim(); e.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); }
    public async Task SaveMessageAsync(ConversationMessage message, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); db.Messages.Add(new MessageEntity { Id = message.Id, ConversationId = message.ConversationId, Role = (int)message.Role, Content = message.Content, CreatedAt = message.CreatedAt, EventType = message.EventType, MetadataJson = message.MetadataJson }); var c = await db.Conversations.FindAsync([message.ConversationId], ct); if (c is not null) c.UpdatedAt = message.CreatedAt; await db.SaveChangesAsync(ct); }
    public async Task<IReadOnlyList<ConversationMessage>> ListMessagesAsync(Guid id, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var rows = await db.Messages.AsNoTracking().Where(x => x.ConversationId == id).Select(x => new ConversationMessage(x.Id, x.ConversationId, (ConversationRole)x.Role, x.Content, x.CreatedAt, x.EventType, x.MetadataJson)).ToListAsync(ct); return rows.OrderBy(x => x.CreatedAt).ToArray(); }
    public async Task SetCodexThreadAsync(Guid id, string threadId, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var e = await db.Conversations.FindAsync([id], ct) ?? throw new KeyNotFoundException(); e.CodexThreadId = threadId; e.NativeSessionId = threadId; e.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(ct); }

    public async Task SetConversationWorkspaceAsync(Guid id, string workingDirectory, AgentKind agentKind,
        WorkspaceExecutionMode isolationMode, string? baseCommitSha = null, string? branchName = null,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Conversations.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        entity.AgentKind = agentKind.ToString().ToLowerInvariant();
        entity.WorkingDirectory = Path.GetFullPath(workingDirectory);
        entity.ProjectPath ??= entity.WorkingDirectory;
        entity.IsolationMode = isolationMode.ToString().ToLowerInvariant();
        entity.BaseCommitSha = baseCommitSha;
        entity.WorktreeBranch = branchName;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task SetConversationAgentAsync(Guid id, AgentKind agentKind, Guid? agentProfileId,
        Guid? modelProviderProfileId, string model, bool resetNativeSession = true, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Conversations.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        entity.AgentKind = agentKind.ToString().ToLowerInvariant();
        entity.AgentProfileId = agentProfileId;
        entity.ModelProviderProfileId = modelProviderProfileId;
        entity.Model = model;
        if (resetNativeSession)
        {
            entity.CodexThreadId = null;
            entity.NativeSessionId = null;
        }
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static ConversationRecord ToConversationRecord(ConversationEntity e)
    {
        var kind = Enum.TryParse<AgentKind>(e.AgentKind, true, out var parsed) ? parsed : AgentKind.Codex;
        // Copilot history remains readable, but the removed runtime must never
        // become the active engine for a reopened conversation.
        if (kind == AgentKind.Copilot) kind = AgentKind.Codex;
        var isolation = Enum.TryParse<WorkspaceExecutionMode>(e.IsolationMode, true, out var mode)
            ? mode : WorkspaceExecutionMode.Direct;
        return new(e.Id, e.Title, e.ProjectPath, e.CodexThreadId, e.Model, e.CreatedAt, e.UpdatedAt,
            e.IsArchived, kind, e.NativeSessionId ?? e.CodexThreadId, e.AgentProfileId,
            e.ModelProviderProfileId, e.WorkingDirectory ?? e.ProjectPath, isolation, e.BaseCommitSha, e.WorktreeBranch);
    }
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
                              ModesJson = db.ProviderReasoning.Where(r => r.ProviderId == provider.Id).Select(r => r.ModesJson).FirstOrDefault(),
                              AliasesJson = db.ProviderAliases.Where(alias => alias.ProviderId == provider.Id)
                                  .Select(alias => alias.AliasesJson).FirstOrDefault()
                          }).ToListAsync(ct);
        return rows.Select(row =>
        {
            var p = row.Provider;
            return new ProviderProfile(p.Id, p.Name, p.BaseUrl, p.Model, p.ReasoningEffort, p.ContextWindow,
                p.AutoCompact, p.RetryCount, p.IdleTimeoutSeconds, p.IsDefault, p.UpdatedAt,
                row.ModelsJson is null ? null : JsonSerializer.Deserialize<string[]>(row.ModelsJson),
                row.AliasesJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(row.AliasesJson),
                row.ModesJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, ReasoningMode>>(row.ModesJson));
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

        if (provider.ReasoningModes is not null)
        {
            var rules = await db.ProviderReasoning.FindAsync([provider.Id], ct);
            if (rules is null)
            {
                rules = new ProviderModelReasoning { ProviderId = provider.Id };
                db.ProviderReasoning.Add(rules);
            }
            rules.ModesJson = JsonSerializer.Serialize(provider.ReasoningModes);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
    public async Task DeleteProviderAsync(Guid id, CancellationToken ct = default) { await using var db = await factory.CreateDbContextAsync(ct); var e = await db.Providers.FindAsync([id], ct); if (e is not null) { db.Providers.Remove(e); await db.SaveChangesAsync(ct); } }
    public async Task<IReadOnlyList<AgentProviderProfile>> ListAgentProvidersAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.AgentProfiles.AsNoTracking()
            .Where(x => x.AgentKind == "codex" || x.AgentKind == "copilot" || x.AgentKind == "claude")
            .OrderBy(x => x.AgentKind).ThenByDescending(x => x.IsDefault).ThenBy(x => x.Name)
            .ToListAsync(ct);
        return rows.Select(ToAgentProviderProfile).ToArray();
    }

    public async Task SaveAgentProviderAsync(AgentProviderProfile provider, CancellationToken ct = default)
    {
        if (provider.AgentKind is not (AgentKind.Codex or AgentKind.Claude))
            throw new ArgumentException("Agent 配置不支持此引擎。", nameof(provider));
        if (!ProviderEndpoints.IsValid(provider.BaseUrl))
            throw new ArgumentException("模型接入点无效。", nameof(provider));
        await using var db = await factory.CreateDbContextAsync(ct);
        if (provider.IsDefault)
            await db.AgentProfiles.Where(x => x.AgentKind == provider.AgentKind.ToString().ToLowerInvariant() && x.Id != provider.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(v => v.IsDefault, false), ct);
        var providerIdText = provider.ModelProviderId.ToString();
        var entity = await db.AgentProfiles.FirstOrDefaultAsync(x => x.AgentKind == provider.AgentKind.ToString().ToLowerInvariant()
            && x.ModelProviderProfileId == providerIdText, ct) ?? new AgentProfileEntity
        {
            Id = provider.Id,
            CreatedAt = DateTimeOffset.UtcNow
        };
        entity.AgentKind = provider.AgentKind.ToString().ToLowerInvariant();
        entity.ModelProviderProfileId = providerIdText;
        entity.Name = provider.Name.Trim();
        entity.Model = provider.Model.Trim();
        entity.WorkingDirectory = InitializeWorkingDirectory(provider.WorkingDirectory);
        entity.IsDefault = provider.IsDefault;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        entity.OptionsJson = JsonSerializer.Serialize(new
        {
            baseUrl = provider.BaseUrl.TrimEnd('/'),
            wireApi = provider.WireApi,
            executablePath = string.IsNullOrWhiteSpace(provider.ExecutablePath) ? null : provider.ExecutablePath.Trim(),
            sandbox = provider.Sandbox?.ToString(),
            approval = provider.Approval?.ToString(),
            reasoningEffort = provider.ReasoningEffort?.ToString()
        });
        if (db.Entry(entity).State == EntityState.Detached) db.AgentProfiles.Add(entity);
        await db.SaveChangesAsync(ct);
    }

    private static AgentProviderProfile ToAgentProviderProfile(AgentProfileEntity entity)
    {
        var kind = Enum.TryParse<AgentKind>(entity.AgentKind, true, out var parsed) ? parsed : AgentKind.Codex;
        string? baseUrl = null;
        var wireApi = "responses";
        string? executablePath = null;
        SandboxPolicy? sandbox = null;
        ApprovalPolicy? approval = null;
        ReasoningEffort? reasoningEffort = null;
        try
        {
            using var json = JsonDocument.Parse(entity.OptionsJson);
            if (json.RootElement.TryGetProperty("baseUrl", out var baseValue)) baseUrl = baseValue.GetString();
            if (json.RootElement.TryGetProperty("wireApi", out var wire)) wireApi = wire.GetString() ?? wireApi;
            if (json.RootElement.TryGetProperty("executablePath", out var executable)) executablePath = executable.GetString();
            sandbox = ParseOptionalEnum<SandboxPolicy>(json.RootElement, "sandbox");
            approval = ParseOptionalEnum<ApprovalPolicy>(json.RootElement, "approval");
            reasoningEffort = ParseOptionalEnum<ReasoningEffort>(json.RootElement, "reasoningEffort");
        }
        catch (JsonException) { }
        var providerId = Guid.TryParse(entity.ModelProviderProfileId, out var parsedProviderId) ? parsedProviderId : Guid.Empty;
        return new(entity.Id, kind, providerId, entity.Name, baseUrl ?? "", entity.Model ?? "", wireApi, entity.IsDefault,
            entity.UpdatedAt, entity.WorkingDirectory, executablePath, sandbox, approval, reasoningEffort);
    }

    private static T? ParseOptionalEnum<T>(JsonElement root, string propertyName) where T : struct, Enum
    {
        if (!root.TryGetProperty(propertyName, out var value)) return null;
        if (value.ValueKind == JsonValueKind.String && Enum.TryParse<T>(value.GetString(), true, out var parsed)
            && Enum.IsDefined(typeof(T), parsed)) return parsed;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            && Enum.IsDefined(typeof(T), number)) return (T)(object)number;
        return null;
    }
    public async Task DeleteAgentProviderAsync(AgentKind agentKind, Guid modelProviderId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var kind = agentKind.ToString().ToLowerInvariant();
        var rows = await db.AgentProfiles.Where(x => x.AgentKind == kind && x.ModelProviderProfileId == modelProviderId.ToString()).ToListAsync(ct);
        if (rows.Count == 0) return;
        db.AgentProfiles.RemoveRange(rows);
        await db.SaveChangesAsync(ct);
    }
    public async Task<AppSettings> GetSettingsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var x = await db.Settings.FindAsync([1], ct) ?? new SettingsEntity();
        var workspace = Enum.TryParse<WorkspaceExecutionMode>(x.DefaultWorkspaceMode, true, out var parsedWorkspace)
            ? parsedWorkspace : WorkspaceExecutionMode.Direct;
        var effort = Enum.IsDefined(typeof(ReasoningEffort), x.DefaultReasoningEffort)
            ? (ReasoningEffort)x.DefaultReasoningEffort : ReasoningEffort.Default;
        return new(x.Theme, x.CodexExecutablePath, x.DefaultModel, (SandboxPolicy)x.Sandbox, (ApprovalPolicy)x.Approval,
            x.LastProjectPath, x.AgentWorkingDirectory, string.IsNullOrWhiteSpace(x.DefaultAgentKinds) ? "codex" : x.DefaultAgentKinds,
            workspace, effort);
    }
    public async Task SaveSettingsAsync(AppSettings s, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var x = await db.Settings.FindAsync([1], ct) ?? new SettingsEntity { Id = 1 };
        x.Theme = s.Theme; x.CodexExecutablePath = s.CodexExecutablePath; x.DefaultModel = s.DefaultModel;
        x.Sandbox = (int)s.Sandbox; x.Approval = (int)s.Approval; x.LastProjectPath = s.LastProjectPath;
        x.AgentWorkingDirectory = InitializeWorkingDirectory(s.AgentWorkingDirectory);
        x.DefaultAgentKinds = string.IsNullOrWhiteSpace(s.DefaultAgentKinds) ? "codex" : s.DefaultAgentKinds;
        x.DefaultWorkspaceMode = s.DefaultWorkspaceMode.ToString().ToLowerInvariant();
        x.DefaultReasoningEffort = (int)s.DefaultReasoningEffort;
        if (db.Entry(x).State == EntityState.Detached) db.Settings.Add(x);
        await db.SaveChangesAsync(ct);
    }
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

    private static string? InitializeWorkingDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var fullPath = Path.GetFullPath(path.Trim());
        Directory.CreateDirectory(fullPath);
        return fullPath;
    }
}

/// <summary>
/// 对 EnsureCreated 创建的本地 SQLite 数据库执行幂等增量升级。
/// EnsureCreated 在已有数据库上不会创建新表或新列，因此这里保留显式版本记录。
/// </summary>
internal static class DesktopSchemaMigrations
{
    private const int CurrentVersion = 3;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task ApplyAsync(DesktopDbContext db, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            if (!await TableExistsAsync(db, "pw_schema_versions", ct) && await HasUserRowsAsync(db, ct))
                await BackupBeforeMigrationAsync(db, ct);

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await ExecuteCommandAsync(db, """
                CREATE TABLE IF NOT EXISTS pw_schema_versions (
                    Version INTEGER NOT NULL PRIMARY KEY,
                    AppliedAt TEXT NOT NULL
                )
                """, ct);

            var version = await ReadVersionAsync(db, ct);
            if (version < CurrentVersion)
            {
                await CreateBaseTablesAsync(db, ct);
                await EnsureConversationColumnsAsync(db, ct);
                await EnsureSettingsColumnsAsync(db, ct);
                await CreateAgentTablesAsync(db, ct);
                await ExecuteCommandAsync(db, """
                    UPDATE conversations
                    SET NativeSessionId = CodexThreadId
                    WHERE (NativeSessionId IS NULL OR NativeSessionId = '')
                      AND CodexThreadId IS NOT NULL AND CodexThreadId <> ''
                    """, ct);
                await ExecuteCommandAsync(db, """
                    UPDATE conversations
                    SET AgentKind = 'codex'
                    WHERE AgentKind IS NULL OR AgentKind = ''
                    """, ct);
                await ExecuteCommandAsync(db, """
                    UPDATE conversations
                    SET IsolationMode = 'direct'
                    WHERE IsolationMode IS NULL OR IsolationMode = ''
                    """, ct);
                await ExecuteCommandAsync(
                    db,
                    "INSERT OR IGNORE INTO pw_schema_versions (Version, AppliedAt) VALUES ($version, $appliedAt)",
                    ct,
                    new SqliteParameter("$version", CurrentVersion),
                    new SqliteParameter("$appliedAt", DateTimeOffset.UtcNow.ToString("O")));
            }

            await transaction.CommitAsync(ct);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<bool> TableExistsAsync(DesktopDbContext db, string table, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name)";
        command.Parameters.Add(new SqliteParameter("$name", table));
        if (command.Connection!.State != System.Data.ConnectionState.Open)
            await command.Connection.OpenAsync(ct);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture) == 1;
    }

    private static async Task<bool> HasUserRowsAsync(DesktopDbContext db, CancellationToken ct)
    {
        return await HasRowsAsync(db, "conversations", () => db.Conversations.AnyAsync(ct), ct)
            || await HasRowsAsync(db, "messages", () => db.Messages.AnyAsync(ct), ct)
            || await HasRowsAsync(db, "providers", () => db.Providers.AnyAsync(ct), ct)
            || await HasRowsAsync(db, "projects", () => db.Projects.AnyAsync(ct), ct)
            || await HasRowsAsync(db, "settings", () => db.Settings.AnyAsync(ct), ct);
    }

    private static async Task<bool> HasRowsAsync(DesktopDbContext db, string table, Func<Task<bool>> query, CancellationToken ct)
        => await TableExistsAsync(db, table, ct) && await query();

    private static async Task BackupBeforeMigrationAsync(DesktopDbContext db, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (db.Database.GetDbConnection() is not SqliteConnection sqlite) return;
        var source = sqlite.DataSource;
        if (string.IsNullOrWhiteSpace(source) || string.Equals(source, ":memory:", StringComparison.OrdinalIgnoreCase)) return;
        var sourcePath = Path.GetFullPath(source);
        if (!File.Exists(sourcePath)) return;
        var directory = Path.GetDirectoryName(sourcePath) ?? Environment.CurrentDirectory;
        var fileName = Path.GetFileName(sourcePath);
        if (Directory.EnumerateFiles(directory, $"{fileName}.backup-v{CurrentVersion}-*.db").Any()) return;
        var backupPath = $"{sourcePath}.backup-v{CurrentVersion}-{DateTime.UtcNow:yyyyMMddHHmmssfff}.db";
        try
        {
            File.Copy(sourcePath, backupPath, overwrite: false);
        }
        catch (IOException) when (Directory.EnumerateFiles(directory, $"{fileName}.backup-v{CurrentVersion}-*.db").Any())
        {
            // 并行启动的另一个实例已经生成了同版本备份。
        }
        await Task.CompletedTask;
    }

    private static async Task<int> ReadVersionAsync(DesktopDbContext db, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT COALESCE(MAX(Version), 0) FROM pw_schema_versions";
        if (command.Connection!.State != System.Data.ConnectionState.Open)
            await command.Connection.OpenAsync(ct);
        var value = await command.ExecuteScalarAsync(ct);
        return value is null or DBNull ? 0 : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task EnsureConversationColumnsAsync(DesktopDbContext db, CancellationToken ct)
    {
        var columns = await ReadColumnsAsync(db, "conversations", ct);
        var additions = new (string Name, string Definition)[]
        {
            ("Title", "TEXT NOT NULL DEFAULT '新建对话'"),
            ("ProjectPath", "TEXT NULL"),
            ("CodexThreadId", "TEXT NULL"),
            ("Model", "TEXT NOT NULL DEFAULT ''"),
            ("CreatedAt", "TEXT NOT NULL DEFAULT '1970-01-01T00:00:00.0000000+00:00'"),
            ("UpdatedAt", "TEXT NOT NULL DEFAULT '1970-01-01T00:00:00.0000000+00:00'"),
            ("IsArchived", "INTEGER NOT NULL DEFAULT 0"),
            ("NativeSessionId", "TEXT NULL"),
            ("AgentKind", "TEXT NOT NULL DEFAULT 'codex'"),
            ("AgentProfileId", "TEXT NULL"),
            ("ModelProviderProfileId", "TEXT NULL"),
            ("WorkingDirectory", "TEXT NULL"),
            ("IsolationMode", "TEXT NOT NULL DEFAULT 'direct'"),
            ("BaseCommitSha", "TEXT NULL"),
            ("WorktreeBranch", "TEXT NULL")
        };

        foreach (var (name, definition) in additions)
        {
            if (columns.Contains(name)) continue;
            try
            {
                await ExecuteCommandAsync(db, $"ALTER TABLE conversations ADD COLUMN {name} {definition}", ct);
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 1 && ex.Message.Contains("duplicate column", StringComparison.OrdinalIgnoreCase))
            {
                // 另一个应用实例可能已经在同一时刻完成了这一步。
            }
        }
    }

    private static async Task<HashSet<string>> ReadColumnsAsync(DesktopDbContext db, string table, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = $"PRAGMA table_info({table})";
        if (command.Connection!.State != System.Data.ConnectionState.Open)
            await command.Connection.OpenAsync(ct);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(ct)) columns.Add(reader.GetString(1));
        return columns;
    }

    private static async Task EnsureSettingsColumnsAsync(DesktopDbContext db, CancellationToken ct)
    {
        var columns = await ReadColumnsAsync(db, "settings", ct);
        var additions = new (string Name, string Definition)[]
        {
            ("AgentWorkingDirectory", "TEXT NULL"),
            ("DefaultAgentKinds", "TEXT NOT NULL DEFAULT 'codex'"),
            ("DefaultWorkspaceMode", "TEXT NOT NULL DEFAULT 'direct'"),
            ("DefaultReasoningEffort", "INTEGER NOT NULL DEFAULT 0")
        };
        foreach (var (name, definition) in additions)
        {
            if (columns.Contains(name)) continue;
            try
            {
                await ExecuteCommandAsync(db, $"ALTER TABLE settings ADD COLUMN {name} {definition}", ct);
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 1 && ex.Message.Contains("duplicate column", StringComparison.OrdinalIgnoreCase))
            {
                // 另一个应用实例可能已经在同一时刻完成了这一步。
            }
        }
    }

    private static async Task CreateBaseTablesAsync(DesktopDbContext db, CancellationToken ct)
    {
        var commands = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS projects (
                Id TEXT NOT NULL PRIMARY KEY,
                Name TEXT NOT NULL,
                Path TEXT NOT NULL,
                LastOpenedAt TEXT NOT NULL,
                IsFavorite INTEGER NOT NULL DEFAULT 0
            )
            """,
            "CREATE UNIQUE INDEX IF NOT EXISTS ix_projects_path ON projects (Path)",
            """
            CREATE TABLE IF NOT EXISTS conversations (
                Id TEXT NOT NULL PRIMARY KEY,
                Title TEXT NOT NULL DEFAULT '新建对话',
                ProjectPath TEXT NULL,
                CodexThreadId TEXT NULL,
                Model TEXT NOT NULL DEFAULT '',
                CreatedAt TEXT NOT NULL DEFAULT '1970-01-01T00:00:00.0000000+00:00',
                UpdatedAt TEXT NOT NULL DEFAULT '1970-01-01T00:00:00.0000000+00:00',
                IsArchived INTEGER NOT NULL DEFAULT 0
            )
            """,
            "CREATE INDEX IF NOT EXISTS ix_conversations_updated ON conversations (UpdatedAt)",
            """
            CREATE TABLE IF NOT EXISTS messages (
                Id TEXT NOT NULL PRIMARY KEY,
                ConversationId TEXT NOT NULL,
                Role INTEGER NOT NULL,
                Content TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                EventType TEXT NULL,
                MetadataJson TEXT NULL
            )
            """,
            "CREATE INDEX IF NOT EXISTS ix_messages_conversation_created ON messages (ConversationId, CreatedAt)",
            """
            CREATE TABLE IF NOT EXISTS providers (
                Id TEXT NOT NULL PRIMARY KEY,
                Name TEXT NOT NULL,
                BaseUrl TEXT NOT NULL,
                Model TEXT NOT NULL,
                ReasoningEffort TEXT NOT NULL DEFAULT 'medium',
                ContextWindow INTEGER NOT NULL DEFAULT 0,
                AutoCompact INTEGER NOT NULL DEFAULT 0,
                RetryCount INTEGER NOT NULL DEFAULT 0,
                IdleTimeoutSeconds INTEGER NOT NULL DEFAULT 0,
                IsDefault INTEGER NOT NULL DEFAULT 0,
                UpdatedAt TEXT NOT NULL
            )
            """,
            """
            CREATE TABLE IF NOT EXISTS mcp_servers (
                Id TEXT NOT NULL PRIMARY KEY,
                Name TEXT NOT NULL,
                Transport TEXT NOT NULL DEFAULT 'stdio',
                Endpoint TEXT NOT NULL DEFAULT '',
                Enabled INTEGER NOT NULL DEFAULT 0,
                CredentialReference TEXT NULL,
                UpdatedAt TEXT NOT NULL
            )
            """,
            """
            CREATE TABLE IF NOT EXISTS settings (
                Id INTEGER NOT NULL PRIMARY KEY,
                Theme TEXT NOT NULL DEFAULT 'system',
                CodexExecutablePath TEXT NULL,
                DefaultModel TEXT NOT NULL DEFAULT '',
                Sandbox INTEGER NOT NULL DEFAULT 1,
                Approval INTEGER NOT NULL DEFAULT 1,
                LastProjectPath TEXT NULL,
                AgentWorkingDirectory TEXT NULL,
                DefaultAgentKinds TEXT NOT NULL DEFAULT 'codex',
                DefaultWorkspaceMode TEXT NOT NULL DEFAULT 'direct',
                DefaultReasoningEffort INTEGER NOT NULL DEFAULT 0
            )
            """
        };
        foreach (var command in commands) await ExecuteCommandAsync(db, command, ct);
    }

    private static async Task CreateAgentTablesAsync(DesktopDbContext db, CancellationToken ct)
    {
        var commands = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS agent_profiles (
                Id TEXT NOT NULL PRIMARY KEY,
                AgentKind TEXT NOT NULL DEFAULT 'codex',
                Name TEXT NOT NULL,
                ModelProviderProfileId TEXT NULL,
                Model TEXT NULL,
                WorkingDirectory TEXT NULL,
                OptionsJson TEXT NOT NULL DEFAULT '{}',
                IsDefault INTEGER NOT NULL DEFAULT 0,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            )
            """,
            """
            CREATE UNIQUE INDEX IF NOT EXISTS ix_agent_profiles_kind_name
            ON agent_profiles (AgentKind, Name)
            """,
            """
            CREATE TABLE IF NOT EXISTS comparison_groups (
                Id TEXT NOT NULL PRIMARY KEY,
                ProjectPath TEXT NULL,
                WorkspaceMode TEXT NOT NULL DEFAULT 'direct',
                BaseCommitSha TEXT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                Status TEXT NOT NULL DEFAULT 'active'
            )
            """,
            """
            CREATE TABLE IF NOT EXISTS comparison_participants (
                ComparisonGroupId TEXT NOT NULL,
                ConversationId TEXT NOT NULL,
                AgentProfileId TEXT NULL,
                AgentKind TEXT NOT NULL DEFAULT 'codex',
                WorkingDirectory TEXT NULL,
                BranchName TEXT NULL,
                BaseCommitSha TEXT NULL,
                RunOrder INTEGER NOT NULL DEFAULT 0,
                CreatedAt TEXT NOT NULL,
                PRIMARY KEY (ComparisonGroupId, ConversationId)
            )
            """,
            """
            CREATE INDEX IF NOT EXISTS ix_comparison_participants_run_order
            ON comparison_participants (RunOrder)
            """,
            """
            CREATE TABLE IF NOT EXISTS agent_runs (
                Id TEXT NOT NULL PRIMARY KEY,
                ConversationId TEXT NOT NULL,
                ComparisonGroupId TEXT NULL,
                DispatchId TEXT NULL,
                AgentKind TEXT NOT NULL DEFAULT 'codex',
                NativeSessionId TEXT NULL,
                WorkingDirectory TEXT NOT NULL,
                Status TEXT NOT NULL DEFAULT 'queued',
                SnapshotJson TEXT NOT NULL DEFAULT '{}',
                PartialOutput TEXT NOT NULL DEFAULT '',
                Error TEXT NULL,
                CreatedAt TEXT NOT NULL,
                StartedAt TEXT NULL,
                CompletedAt TEXT NULL,
                StopRequestedAt TEXT NULL,
                StopConfirmed INTEGER NOT NULL DEFAULT 0
            )
            """,
            """
            CREATE INDEX IF NOT EXISTS ix_agent_runs_conversation_created
            ON agent_runs (ConversationId, CreatedAt)
            """,
            """
            CREATE INDEX IF NOT EXISTS ix_agent_runs_group_created
            ON agent_runs (ComparisonGroupId, CreatedAt)
            """,
            """
            CREATE INDEX IF NOT EXISTS ix_agent_runs_status
            ON agent_runs (Status)
            """,
            """
            CREATE TABLE IF NOT EXISTS agent_events (
                Id TEXT NOT NULL PRIMARY KEY,
                RunId TEXT NOT NULL,
                ConversationId TEXT NOT NULL,
                Sequence INTEGER NOT NULL,
                Kind TEXT NOT NULL DEFAULT 'status',
                Text TEXT NULL,
                PayloadJson TEXT NOT NULL DEFAULT '{}',
                CreatedAt TEXT NOT NULL,
                UNIQUE (RunId, Sequence)
            )
            """,
            """
            CREATE TABLE IF NOT EXISTS workspace_leases (
                WorkingDirectory TEXT NOT NULL PRIMARY KEY,
                OwnerId TEXT NOT NULL,
                RunId TEXT NULL,
                AcquiredAt TEXT NOT NULL,
                ExpiresAt TEXT NOT NULL
            )
            """
        };
        foreach (var command in commands) await ExecuteCommandAsync(db, command, ct);
    }

    private static async Task ExecuteCommandAsync(DesktopDbContext db, string sql, CancellationToken ct, params DbParameter[] parameters)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        foreach (var parameter in parameters) command.Parameters.Add(parameter);
        if (command.Connection!.State != System.Data.ConnectionState.Open)
            await command.Connection.OpenAsync(ct);
        await command.ExecuteNonQueryAsync(ct);
    }
}

internal static class DirectoryValidation { public static void ShouldBeTrue(this bool value, string message) { if (!value) throw new DirectoryNotFoundException(message); } }

public static class InfrastructureRegistration
{
    public static IServiceCollection AddDesktopInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ParaWorkspace.Desktop"); Directory.CreateDirectory(dataDir);
        var dbPath = configuration["Desktop:DatabasePath"] ?? Path.Combine(dataDir, "workspace.db");
        // SQLite uses a short busy timeout so two desktop instances can serialize
        // lease writes instead of surfacing a transient database-lock error.
        services.AddSingleton<SqlitePoolCleanup>();
        services.AddPooledDbContextFactory<DesktopDbContext>(o => o.UseSqlite($"Data Source={dbPath};Cache=Shared;Default Timeout=30"));
        services.AddSingleton<IWorkspaceRepository, WorkspaceRepository>();
        services.AddSingleton<IAgentPersistenceStore, AgentPersistenceStore>();
        services.AddSingleton<IWorkspaceExecutionService, WorkspaceExecutionService>();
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
        services.AddSingleton<IAnthropicConnectionTester, AnthropicConnectionTester>();
        return services;
    }
}

/// <summary>
/// Releases native SQLite handles retained by connection pooling when the
/// desktop service provider shuts down.
/// </summary>
public sealed class SqlitePoolCleanup : IDisposable
{
    public void Dispose() => SqliteConnection.ClearAllPools();
}
