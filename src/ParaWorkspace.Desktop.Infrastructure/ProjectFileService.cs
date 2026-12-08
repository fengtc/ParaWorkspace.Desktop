using System.Text.RegularExpressions;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Infrastructure;

public sealed class ProjectFileService : IProjectFileService
{
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase) { ".cs", ".razor", ".csproj", ".sln", ".slnx", ".json", ".md", ".txt", ".xml", ".xaml", ".css", ".js", ".ts", ".yml", ".yaml", ".sql", ".html" };
    private static readonly HashSet<string> LinkedTextExtensions = new(TextExtensions, StringComparer.OrdinalIgnoreCase)
    {
        ".py", ".fs", ".fsx", ".cpp", ".c", ".h", ".hpp", ".go", ".rs", ".java", ".kt", ".sh",
        ".ps1", ".bat", ".cmd", ".jsx", ".tsx", ".vue", ".toml", ".csv", ".tsv", ".props", ".targets"
    };
    private static readonly Regex LinkLine = new(@"#(?:L|line-)?(\d+)(?:-L?\d+)?$|:(\d+)(?::\d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private const int MaxPreviewLines = 200;
    public Task<IReadOnlyList<FilePreview>> ListFilesAsync(string root, CancellationToken ct = default)
    {
        var full = Path.GetFullPath(root); if (!Directory.Exists(full)) return Task.FromResult<IReadOnlyList<FilePreview>>([]);
        var result = Directory.EnumerateFileSystemEntries(full, "*", SearchOption.AllDirectories).Where(x => !x.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) && !x.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !x.Contains(Path.DirectorySeparatorChar + ".git" + Path.DirectorySeparatorChar)).Take(500).Select(x => new FilePreview(Path.GetRelativePath(full, x), Directory.Exists(x) ? 0 : new FileInfo(x).Length, Directory.Exists(x))).OrderBy(x => x.RelativePath).ToArray();
        return Task.FromResult<IReadOnlyList<FilePreview>>(result);
    }
    public async Task<FilePreview?> ReadTextFileAsync(string root, string relativePath, CancellationToken ct = default)
    {
        var fullRoot = Path.GetFullPath(root); var full = Path.GetFullPath(Path.Combine(fullRoot, relativePath)); if (!full.StartsWith(fullRoot + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) || !File.Exists(full)) return null; if (!TextExtensions.Contains(Path.GetExtension(full))) return null;
        var content = await File.ReadAllTextAsync(full, ct); return new(Path.GetRelativePath(fullRoot, full), new FileInfo(full).Length, false, content.Length > 20_000 ? content[..20_000] : content);
    }

    public async Task<LinkedFilePreview> ReadLinkedFileAsync(string root, string link, CancellationToken cancellationToken = default)
    {
        var path = link.Trim();
        var match = LinkLine.Match(path);
        int? requestedLine = null;
        if (match.Success)
        {
            var number = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            if (!int.TryParse(number, out var line) || line < 1)
                throw new InvalidOperationException("文件链接中的行号无效。");
            requestedLine = line;
            path = path[..match.Index];
        }

        if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(path, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc)
                throw new InvalidOperationException("无法预览此文件链接。");
            path = uri.LocalPath;
        }
        else
        {
            var fragment = path.IndexOf('#');
            if (fragment >= 0) path = path[..fragment];
            path = Uri.UnescapeDataString(path);
            if (OperatingSystem.IsWindows() && path.Length >= 4 && path[0] == '/' && path[2] == ':')
                path = path[1..];
        }

        if (string.IsNullOrWhiteSpace(path) || (Path.IsPathRooted(path) && !Path.IsPathFullyQualified(path)))
            throw new InvalidOperationException("无法预览此文件链接。");

        var project = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(path, project);
        var relative = Path.GetRelativePath(project, fullPath);
        var parts = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        if (Path.IsPathRooted(relative) || relative == "." || parts.Length == 0
            || parts.Any(part => part == ".." || part.Equals(".git", StringComparison.OrdinalIgnoreCase) || part.Contains(':')))
            throw new InvalidOperationException("只能预览当前项目目录中的文件。");

        var current = project;
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("无法预览经由符号链接访问的文件。");
        }

        var file = new FileInfo(fullPath);
        if (!file.Exists || (!LinkedTextExtensions.Contains(file.Extension) && file.Name is not ("README" or "LICENSE" or "Dockerfile" or "Makefile" or ".gitignore")))
            throw new InvalidOperationException("此文件类型暂不支持预览。");
        if (file.Length > 2 * 1024 * 1024)
            throw new InvalidOperationException("文件超过 2 MB，无法在抽屉中预览。");

        var lines = new List<string>(MaxPreviewLines + 1);
        var firstLine = Math.Max(1, requestedLine.GetValueOrDefault(1) - 40);
        var total = 0;
        using var reader = new StreamReader(fullPath, detectEncodingFromByteOrderMarks: true);
        while (lines.Count <= MaxPreviewLines && await reader.ReadLineAsync(cancellationToken) is { } lineText)
        {
            total++;
            if (total >= firstLine)
                lines.Add(lineText.Length <= 4000 ? lineText : lineText[..4000] + "…");
        }
        if (requestedLine > total)
            throw new InvalidOperationException("链接指向的行号已超出文件范围。");

        return new(relative, lines.Take(MaxPreviewLines).ToArray(), firstLine, requestedLine, lines.Count > MaxPreviewLines);
    }
    public Task OpenInExplorerAsync(string path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!Directory.Exists(path) && !File.Exists(path)) throw new FileNotFoundException(path);
        var opener = OperatingSystem.IsWindows() ? "explorer.exe"
            : OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() ? "/usr/bin/open" : "xdg-open";
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(opener)
        {
            ArgumentList = { Path.GetFullPath(path) },
            UseShellExecute = false
        });
        return Task.CompletedTask;
    }
}
