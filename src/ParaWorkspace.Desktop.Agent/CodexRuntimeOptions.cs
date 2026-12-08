namespace ParaWorkspace.Desktop.Agent;

public sealed class CodexRuntimeOptions
{
    public string ExecutablePath { get; set; } = "codex";
    public string? DefaultModel { get; set; } = "gpt-5.1-codex";
    public int StartupTimeoutSeconds { get; set; } = 30;
    public bool ImportUserConfig { get; set; } = true;
    public string? UserConfigPath { get; set; }
}
