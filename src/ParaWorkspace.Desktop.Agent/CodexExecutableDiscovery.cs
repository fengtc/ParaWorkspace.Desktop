namespace ParaWorkspace.Desktop.Agent;

public sealed class CodexExecutableDiscovery(Func<string?>? installedExecutable = null)
{
    public string? Find(string? configured = null)
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "runtime", "codex.exe");
        if (OperatingSystem.IsWindows() && IsUsableExecutable(bundled)) return bundled;
        var name = string.IsNullOrWhiteSpace(configured) ? "codex" : configured.Trim().Trim('"');
        if (Path.IsPathFullyQualified(name) && IsUsableExecutable(name)) return name;

        var executable = OperatingSystem.IsWindows() ? "codex.exe" : "codex";
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var directory in directories)
        {
            var path = Path.Combine(directory.Trim('"'), executable);
            if (Path.IsPathFullyQualified(path) && IsUsableExecutable(path)) return path;
        }

        var installed = installedExecutable?.Invoke();
        return IsUsableExecutable(installed) ? installed : null;
    }

    private static bool IsUsableExecutable(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> prefix = stackalloc byte[64];
            var read = stream.Read(prefix);
            var text = System.Text.Encoding.UTF8.GetString(prefix[..read]);
            return !text.StartsWith("version https://git-lfs.github.com/spec/v1", StringComparison.Ordinal);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
