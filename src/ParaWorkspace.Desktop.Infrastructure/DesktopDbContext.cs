using Microsoft.EntityFrameworkCore;

namespace ParaWorkspace.Desktop.Infrastructure;

public sealed class DesktopDbContext(DbContextOptions<DesktopDbContext> options) : DbContext(options)
{
    public DbSet<ProjectEntity> Projects => Set<ProjectEntity>();
    public DbSet<ConversationEntity> Conversations => Set<ConversationEntity>();
    public DbSet<MessageEntity> Messages => Set<MessageEntity>();
    public DbSet<ProviderEntity> Providers => Set<ProviderEntity>();
    public DbSet<ProviderModelCatalog> ProviderModels => Set<ProviderModelCatalog>();
    public DbSet<ProviderModelAliases> ProviderAliases => Set<ProviderModelAliases>();
    public DbSet<ProviderModelReasoning> ProviderReasoning => Set<ProviderModelReasoning>();
    public DbSet<McpServerEntity> McpServers => Set<McpServerEntity>();
    public DbSet<SettingsEntity> Settings => Set<SettingsEntity>();
    public DbSet<AgentProfileEntity> AgentProfiles => Set<AgentProfileEntity>();
    public DbSet<ComparisonGroupEntity> ComparisonGroups => Set<ComparisonGroupEntity>();
    public DbSet<ComparisonParticipantEntity> ComparisonParticipants => Set<ComparisonParticipantEntity>();
    public DbSet<AgentRunEntity> AgentRuns => Set<AgentRunEntity>();
    public DbSet<AgentEventEntity> AgentEvents => Set<AgentEventEntity>();
    public DbSet<WorkspaceLeaseEntity> WorkspaceLeases => Set<WorkspaceLeaseEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProjectEntity>(e => { e.ToTable("projects"); e.HasKey(x => x.Id); e.HasIndex(x => x.Path).IsUnique(); e.Property(x => x.Name).HasMaxLength(256); e.Property(x => x.Path).HasMaxLength(2048); });
        modelBuilder.Entity<ConversationEntity>(e =>
        {
            e.ToTable("conversations");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UpdatedAt);
            e.HasIndex(x => x.AgentKind);
            e.HasIndex(x => x.NativeSessionId);
            e.Property(x => x.Title).HasMaxLength(512);
            e.Property(x => x.CodexThreadId).HasMaxLength(256);
            e.Property(x => x.NativeSessionId).HasMaxLength(256);
            e.Property(x => x.AgentKind).HasMaxLength(32);
            e.Property(x => x.WorkingDirectory).HasMaxLength(2048);
            e.Property(x => x.IsolationMode).HasMaxLength(32);
            e.Property(x => x.BaseCommitSha).HasMaxLength(128);
            e.Property(x => x.WorktreeBranch).HasMaxLength(256);
        });
        modelBuilder.Entity<MessageEntity>(e => { e.ToTable("messages"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.ConversationId, x.CreatedAt }); e.Property(x => x.Content).IsRequired(); });
        modelBuilder.Entity<ProviderEntity>(e => { e.ToTable("providers"); e.HasKey(x => x.Id); e.Property(x => x.BaseUrl).HasMaxLength(2048); e.Property(x => x.Model).HasMaxLength(256); });
        modelBuilder.Entity<ProviderModelCatalog>(e =>
        {
            e.ToTable("provider_model_catalogs");
            e.HasKey(x => x.ProviderId);
            e.HasOne<ProviderEntity>().WithOne().HasForeignKey<ProviderModelCatalog>(x => x.ProviderId);
        });
        modelBuilder.Entity<ProviderModelAliases>(e =>
        {
            e.ToTable("provider_model_aliases");
            e.HasKey(x => x.ProviderId);
            e.HasOne<ProviderEntity>().WithOne().HasForeignKey<ProviderModelAliases>(x => x.ProviderId);
        });
        modelBuilder.Entity<ProviderModelReasoning>(e =>
        {
            e.ToTable("provider_model_reasoning");
            e.HasKey(x => x.ProviderId);
            e.HasOne<ProviderEntity>().WithOne().HasForeignKey<ProviderModelReasoning>(x => x.ProviderId);
        });
        modelBuilder.Entity<McpServerEntity>(e => { e.ToTable("mcp_servers"); e.HasKey(x => x.Id); e.Property(x => x.Endpoint).HasMaxLength(2048); });
        modelBuilder.Entity<SettingsEntity>(e => { e.ToTable("settings"); e.HasKey(x => x.Id); });
        modelBuilder.Entity<AgentProfileEntity>(e =>
        {
            e.ToTable("agent_profiles");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.AgentKind, x.Name }).IsUnique();
            e.Property(x => x.AgentKind).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(256);
            e.Property(x => x.Model).HasMaxLength(256);
            e.Property(x => x.WorkingDirectory).HasMaxLength(2048);
            e.Property(x => x.OptionsJson).IsRequired();
        });
        modelBuilder.Entity<ComparisonGroupEntity>(e =>
        {
            e.ToTable("comparison_groups");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CreatedAt);
            e.Property(x => x.WorkspaceMode).HasMaxLength(32);
            e.Property(x => x.BaseCommitSha).HasMaxLength(128);
            e.Property(x => x.ProjectPath).HasMaxLength(2048);
        });
        modelBuilder.Entity<ComparisonParticipantEntity>(e =>
        {
            e.ToTable("comparison_participants");
            e.HasKey(x => new { x.ComparisonGroupId, x.ConversationId });
            e.HasIndex(x => x.RunOrder);
            e.Property(x => x.AgentKind).HasMaxLength(32);
            e.Property(x => x.WorkingDirectory).HasMaxLength(2048);
            e.Property(x => x.BranchName).HasMaxLength(256);
        });
        modelBuilder.Entity<AgentRunEntity>(e =>
        {
            e.ToTable("agent_runs");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ConversationId, x.CreatedAt });
            e.HasIndex(x => new { x.ComparisonGroupId, x.CreatedAt });
            e.HasIndex(x => x.Status);
            e.Property(x => x.AgentKind).HasMaxLength(32);
            e.Property(x => x.Status).HasMaxLength(32);
            e.Property(x => x.NativeSessionId).HasMaxLength(256);
            e.Property(x => x.WorkingDirectory).HasMaxLength(2048);
            e.Property(x => x.SnapshotJson).IsRequired();
            e.Property(x => x.PartialOutput).IsRequired();
        });
        modelBuilder.Entity<AgentEventEntity>(e =>
        {
            e.ToTable("agent_events");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.RunId, x.Sequence }).IsUnique();
            e.Property(x => x.Kind).HasMaxLength(64);
            e.Property(x => x.Text).IsRequired(false);
            e.Property(x => x.PayloadJson).IsRequired();
        });
        modelBuilder.Entity<WorkspaceLeaseEntity>(e =>
        {
            e.ToTable("workspace_leases");
            e.HasKey(x => x.WorkingDirectory);
            e.Property(x => x.WorkingDirectory).HasMaxLength(2048);
            e.Property(x => x.OwnerId).HasMaxLength(128);
            e.Property(x => x.RunId).HasMaxLength(64);
        });
    }
}

public sealed class ProjectEntity { public Guid Id { get; set; } public string Name { get; set; } = ""; public string Path { get; set; } = ""; public DateTimeOffset LastOpenedAt { get; set; } public bool IsFavorite { get; set; } }
public sealed class ConversationEntity
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string? ProjectPath { get; set; }
    // 保留旧字段用于兼容，新的运行时统一使用 NativeSessionId。
    public string? CodexThreadId { get; set; }
    public string? NativeSessionId { get; set; }
    public string AgentKind { get; set; } = "codex";
    public Guid? AgentProfileId { get; set; }
    public Guid? ModelProviderProfileId { get; set; }
    public string? WorkingDirectory { get; set; }
    public string IsolationMode { get; set; } = "direct";
    public string? BaseCommitSha { get; set; }
    public string? WorktreeBranch { get; set; }
    public string Model { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public bool IsArchived { get; set; }
}
public sealed class MessageEntity { public Guid Id { get; set; } public Guid ConversationId { get; set; } public int Role { get; set; } public string Content { get; set; } = ""; public DateTimeOffset CreatedAt { get; set; } public string? EventType { get; set; } public string? MetadataJson { get; set; } }
public sealed class ProviderEntity { public Guid Id { get; set; } public string Name { get; set; } = ""; public string BaseUrl { get; set; } = ""; public string Model { get; set; } = ""; public string ReasoningEffort { get; set; } = "medium"; public int ContextWindow { get; set; } public bool AutoCompact { get; set; } public int RetryCount { get; set; } public int IdleTimeoutSeconds { get; set; } public bool IsDefault { get; set; } public DateTimeOffset UpdatedAt { get; set; } }
public sealed class ProviderModelCatalog
{
    public Guid ProviderId { get; set; }
    public string ModelsJson { get; set; } = "[]";
}
public sealed class ProviderModelAliases
{
    public Guid ProviderId { get; set; }
    public string AliasesJson { get; set; } = "{}";
}
public sealed class ProviderModelReasoning
{
    public Guid ProviderId { get; set; }
    public string ModesJson { get; set; } = "{}";
}
public sealed class McpServerEntity { public Guid Id { get; set; } public string Name { get; set; } = ""; public string Transport { get; set; } = "stdio"; public string Endpoint { get; set; } = ""; public bool Enabled { get; set; } public string? CredentialReference { get; set; } public DateTimeOffset UpdatedAt { get; set; } }
public sealed class SettingsEntity
{
    public int Id { get; set; }
    public string Theme { get; set; } = "system";
    public string? CodexExecutablePath { get; set; }
    public string DefaultModel { get; set; } = "";
    public int Sandbox { get; set; } = 1;
    public int Approval { get; set; } = 1;
    public string? LastProjectPath { get; set; }
    public string? AgentWorkingDirectory { get; set; }
    public string DefaultAgentKinds { get; set; } = "codex";
    public string DefaultWorkspaceMode { get; set; } = "direct";
    public int DefaultReasoningEffort { get; set; }
}

public sealed class AgentProfileEntity
{
    public Guid Id { get; set; }
    public string AgentKind { get; set; } = "codex";
    public string Name { get; set; } = "";
    public string? ModelProviderProfileId { get; set; }
    public string? Model { get; set; }
    public string? WorkingDirectory { get; set; }
    public string OptionsJson { get; set; } = "{}";
    public bool IsDefault { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ComparisonGroupEntity
{
    public Guid Id { get; set; }
    public string? ProjectPath { get; set; }
    public string WorkspaceMode { get; set; } = "direct";
    public string? BaseCommitSha { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string Status { get; set; } = "active";
}

public sealed class ComparisonParticipantEntity
{
    public Guid ComparisonGroupId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid? AgentProfileId { get; set; }
    public string AgentKind { get; set; } = "codex";
    public string? WorkingDirectory { get; set; }
    public string? BranchName { get; set; }
    public string? BaseCommitSha { get; set; }
    public int RunOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AgentRunEntity
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public Guid? ComparisonGroupId { get; set; }
    public string? DispatchId { get; set; }
    public string AgentKind { get; set; } = "codex";
    public string? NativeSessionId { get; set; }
    public string WorkingDirectory { get; set; } = "";
    public string Status { get; set; } = "queued";
    public string SnapshotJson { get; set; } = "{}";
    public string PartialOutput { get; set; } = "";
    public string? Error { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? StopRequestedAt { get; set; }
    public bool StopConfirmed { get; set; }
}

public sealed class AgentEventEntity
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public Guid ConversationId { get; set; }
    public int Sequence { get; set; }
    public string Kind { get; set; } = "status";
    public string? Text { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class WorkspaceLeaseEntity
{
    public string WorkingDirectory { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string? RunId { get; set; }
    public DateTimeOffset AcquiredAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

