using System.IO.Compression;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Infrastructure;

public sealed class SkillHubCatalog(IHttpClientFactory clients, string codexHome) : ISkillHubCatalog
{
    private const int MaxFiles = 4096;
    private const long MaxExpandedBytes = 96L * 1024 * 1024;
    private static readonly Regex Device = new(@"^(con|prn|aux|nul|conin\$|conout\$|(com|lpt)[0-9¹²³])(\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public async Task<HubSkillPage> SearchAsync(string keyword, int page, int pageSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        using var client = clients.CreateClient("skillhub");
        var url = $"api/skills?page={page}&pageSize={pageSize}&sortBy=score&order=desc&keyword={Uri.EscapeDataString(keyword.Trim())}";
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<Envelope>(ct);
        if (result is not { Code: 0, Data.Skills: { } skills })
            throw new InvalidDataException("SkillHub 目录暂不可用。");
        return new(skills.Select(s => new HubSkill(s.Namespace?.PublicSlug ?? s.Slug, s.Namespace?.Handle ?? "", s.Name ?? s.Slug,
            s.DescriptionZh ?? s.Description ?? "", s.Version, s.Score)).ToArray(), result.Data.Total);
    }

    private string InstallDirectory(HubSkill skill)
    {
        // Use the registry identity, never a publisher-supplied filesystem path.
        var identity = Encoding.UTF8.GetBytes(skill.Namespace + "\0" + skill.Slug);
        return Path.Combine(codexHome, "skills", "skillhub-" + Convert.ToHexStringLower(SHA256.HashData(identity))[..32]);
    }

    public bool IsInstalled(HubSkill skill) => File.Exists(Path.Combine(InstallDirectory(skill), "SKILL.md"));

    public async Task<SkillInfo> InstallAsync(HubSkill skill, CancellationToken ct)
    {
        var target = InstallDirectory(skill);
        if (IsInstalled(skill)) return await SkillsCatalog.DescribeAsync(Path.Combine(target, "SKILL.md"), ct);
        var url = "api/v1/download?slug=" + Uri.EscapeDataString(skill.Slug);
        if (skill.Namespace.Length > 0) url += "&namespace=" + Uri.EscapeDataString(skill.Namespace);
        if (!string.IsNullOrEmpty(skill.Version)) url += "&version=" + Uri.EscapeDataString(skill.Version);
        using var client = clients.CreateClient("skillhub");
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync(ct));
        if (zip.Entries.Count is 0 or > MaxFiles) throw new InvalidDataException("技能包文件数量异常。");
        var staging = Directory.CreateDirectory(Path.Combine(codexHome, "skillhub-staging", Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await ExtractAsync(zip, staging, ct);
            var package = staging;
            if (!File.Exists(Path.Combine(package, "SKILL.md")))
            {
                var folders = Directory.GetDirectories(staging);
                if (folders.Length != 1 || !File.Exists(Path.Combine(folders[0], "SKILL.md")))
                    throw new InvalidDataException("技能包中未找到入口 SKILL.md。");
                package = folders[0];
            }
            var manifest = Path.Combine(package, "SKILL.md");
            var info = await SkillsCatalog.DescribeAsync(manifest, ct, requireHeader: true);
            await File.WriteAllTextAsync(Path.Combine(package, ".paraworkspace-skill.json"),
                JsonSerializer.Serialize(new LocalizedSkillMetadata(skill.Description)), ct);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            ct.ThrowIfCancellationRequested();
            try { Directory.Move(package, target); }
            catch (IOException) when (IsInstalled(skill))
            {
                return await SkillsCatalog.DescribeAsync(Path.Combine(target, "SKILL.md"), ct);
            }
            return info with { Directory = target, FilePath = Path.Combine(target, "SKILL.md") };
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static async Task ExtractAsync(ZipArchive zip, string staging, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long remaining = MaxExpandedBytes;
        foreach (var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();
            var relative = entry.FullName.Replace('\\', '/');
            while (relative.StartsWith("./", StringComparison.Ordinal)) relative = relative[2..];
            if (relative.Length == 0) continue;
            var segments = relative.TrimEnd('/').Split('/');
            if (segments.Any(s => s.Length == 0 || s.EndsWith('.') || s.EndsWith(' ') ||
                s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || s.Contains(':') || Device.IsMatch(s)) ||
                (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("技能包包含不支持的路径或链接。");
            var path = Path.Combine(staging, Path.Combine(segments));
            if (relative.EndsWith('/')) { Directory.CreateDirectory(path); continue; }
            if (entry.Length > remaining) throw new InvalidDataException("技能包解压后超过 96 MB。");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input = entry.Open();
            await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            int count;
            while ((count = await input.ReadAsync(buffer, ct)) > 0)
            {
                remaining -= count;
                if (remaining < 0) throw new InvalidDataException("技能包解压后超过 96 MB。");
                await output.WriteAsync(buffer.AsMemory(0, count), ct);
            }
        }
    }

    private sealed record Envelope(int Code, CatalogData? Data);
    private sealed record CatalogData(List<Entry>? Skills, int Total);
    private sealed record Owner(string? Handle, string? PublicSlug);
    private sealed record LocalizedSkillMetadata(string? DescriptionZh);
    private sealed record Entry(string Slug, string? Name, string? Description,
        [property: JsonPropertyName("description_zh")] string? DescriptionZh, string? Version, double? Score, Owner? Namespace);
}
