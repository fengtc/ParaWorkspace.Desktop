using System.Text.RegularExpressions;
using System.Text.Json;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Infrastructure;

public sealed class SkillsCatalog : ISkillsCatalog
{
    public async Task<IReadOnlyList<SkillInfo>> DiscoverAsync(string? projectPath = null, CancellationToken cancellationToken = default)
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new[] { Path.Combine(DesktopCodexPaths.Home, "skills"), Path.Combine(user, ".codex", "skills"),
            Path.Combine(user, ".agents", "skills"), projectPath is null ? null : Path.Combine(projectPath, ".codex", "skills"),
            projectPath is null ? null : Path.Combine(projectPath, ".agents", "skills") }.OfType<string>()
            .Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        var result = new List<SkillInfo>();
        var scan = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var root in roots)
            foreach (var file in Directory.EnumerateFiles(root, "SKILL.md", scan))
            {
                cancellationToken.ThrowIfCancellationRequested();
                result.Add(await DescribeAsync(file, cancellationToken));
            }
        return result.DistinctBy(x => x.FilePath, StringComparer.OrdinalIgnoreCase).OrderBy(x => x.Name).ToArray();
    }

    internal static async Task<SkillInfo> DescribeAsync(string file, CancellationToken ct, bool requireHeader = false)
    {
        using var reader = File.OpenText(file);
        var header = new char[8192];
        var count = await reader.ReadBlockAsync(header.AsMemory(), ct);
        var text = new string(header, 0, count);
        var name = Regex.Match(text, @"(?m)^name:[ \t]*(.+)$").Groups[1].Value.Trim().Trim('"', '\'');
        var description = Regex.Match(text, @"(?m)^description_zh:[ \t]*(.+)$").Groups[1].Value.Trim().Trim('"', '\'');
        if (description.Length == 0)
            description = Regex.Match(text, @"(?m)^description:[ \t]*(.+)$").Groups[1].Value.Trim().Trim('"', '\'');
        var localized = await ReadLocalizedDescriptionAsync(Path.GetDirectoryName(file)!, ct);
        if (!string.IsNullOrWhiteSpace(localized)) description = localized;
        if (requireHeader && (!text.StartsWith("---", StringComparison.Ordinal) || name.Length == 0 || description.Length == 0))
            throw new InvalidDataException("SKILL.md 缺少 Codex 所需的名称或说明。");
        var directory = Path.GetDirectoryName(file)!;
        return new(name.Length == 0 ? Path.GetFileName(directory) : name, description, directory, file);
    }

    private static async Task<string?> ReadLocalizedDescriptionAsync(string directory, CancellationToken ct)
    {
        var metadata = Path.Combine(directory, ".paraworkspace-skill.json");
        if (!File.Exists(metadata)) return null;
        try
        {
            var data = await File.ReadAllTextAsync(metadata, ct);
            return JsonSerializer.Deserialize<LocalizedSkillMetadata>(data)?.DescriptionZh;
        }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
    }

    private sealed record LocalizedSkillMetadata(string? DescriptionZh);
    public async Task<string?> ReadAsync(SkillInfo skill, CancellationToken cancellationToken = default) => File.Exists(skill.FilePath) ? await File.ReadAllTextAsync(skill.FilePath, cancellationToken) : null;
}
