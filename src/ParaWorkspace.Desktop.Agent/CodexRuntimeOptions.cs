namespace ParaWorkspace.Desktop.Agent;

public sealed class CodexRuntimeOptions
{
    public string ExecutablePath { get; set; } = "codex";
    public string? DefaultModel { get; set; } = "gpt-5.1-codex";
    public int StartupTimeoutSeconds { get; set; } = 30;
}
