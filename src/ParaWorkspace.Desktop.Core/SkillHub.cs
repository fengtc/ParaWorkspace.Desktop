namespace ParaWorkspace.Desktop.Core;

public static class DesktopCodexPaths
{
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ParaWorkspace.Desktop", "codex-home");
}

public sealed record HubSkill(string Slug, string Namespace, string Name, string Description, string? Version, double? Score);
public sealed record HubSkillPage(IReadOnlyList<HubSkill> Items, int Total);

public interface ISkillHubCatalog
{
    Task<HubSkillPage> SearchAsync(string keyword, int page, int pageSize, CancellationToken cancellationToken);
    bool IsInstalled(HubSkill skill);
    Task<SkillInfo> InstallAsync(HubSkill skill, CancellationToken cancellationToken);
}
