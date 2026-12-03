namespace ParaWorkspace.Desktop.Agent;

public sealed class CodexExecutableDiscovery(Func<string?>? installedExecutable = null)
{
    public string? Find(string? configured = null)
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "runtime", "codex.exe");
        if (OperatingSystem.IsWindows() && File.Exists(bundled)) return bundled;
        var name = string.IsNullOrWhiteSpace(configured) ? "codex" : configured.Trim().Trim('"');
        if (Path.IsPathFullyQualified(name) && File.Exists(name)) return name;

        var executable = OperatingSystem.IsWindows() ? "codex.exe" : "codex";
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var directory in directories)
        {
            var path = Path.Combine(directory.Trim('"'), executable);
            if (Path.IsPathFullyQualified(path) && File.Exists(path)) return path;
        }

        var installed = installedExecutable?.Invoke();
        return File.Exists(installed) ? installed : null;
    }
}
