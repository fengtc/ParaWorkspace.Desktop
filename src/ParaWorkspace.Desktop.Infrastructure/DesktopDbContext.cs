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
    public DbSet<McpServerEntity> McpServers => Set<McpServerEntity>();
    public DbSet<SettingsEntity> Settings => Set<SettingsEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProjectEntity>(e => { e.ToTable("projects"); e.HasKey(x => x.Id); e.HasIndex(x => x.Path).IsUnique(); e.Property(x => x.Name).HasMaxLength(256); e.Property(x => x.Path).HasMaxLength(2048); });
        modelBuilder.Entity<ConversationEntity>(e => { e.ToTable("conversations"); e.HasKey(x => x.Id); e.HasIndex(x => x.UpdatedAt); e.Property(x => x.Title).HasMaxLength(512); e.Property(x => x.CodexThreadId).HasMaxLength(256); });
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
        modelBuilder.Entity<McpServerEntity>(e => { e.ToTable("mcp_servers"); e.HasKey(x => x.Id); e.Property(x => x.Endpoint).HasMaxLength(2048); });
        modelBuilder.Entity<SettingsEntity>(e => { e.ToTable("settings"); e.HasKey(x => x.Id); });
    }
}

public sealed class ProjectEntity { public Guid Id { get; set; } public string Name { get; set; } = ""; public string Path { get; set; } = ""; public DateTimeOffset LastOpenedAt { get; set; } public bool IsFavorite { get; set; } }
public sealed class ConversationEntity { public Guid Id { get; set; } public string Title { get; set; } = ""; public string? ProjectPath { get; set; } public string? CodexThreadId { get; set; } public string Model { get; set; } = ""; public DateTimeOffset CreatedAt { get; set; } public DateTimeOffset UpdatedAt { get; set; } public bool IsArchived { get; set; } }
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
public sealed class McpServerEntity { public Guid Id { get; set; } public string Name { get; set; } = ""; public string Transport { get; set; } = "stdio"; public string Endpoint { get; set; } = ""; public bool Enabled { get; set; } public string? CredentialReference { get; set; } public DateTimeOffset UpdatedAt { get; set; } }
public sealed class SettingsEntity { public int Id { get; set; } public string Theme { get; set; } = "system"; public string? CodexExecutablePath { get; set; } public string DefaultModel { get; set; } = ""; public int Sandbox { get; set; } = 1; public int Approval { get; set; } = 1; public string? LastProjectPath { get; set; } }

