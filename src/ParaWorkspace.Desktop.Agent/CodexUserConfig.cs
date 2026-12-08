using System.Globalization;

namespace ParaWorkspace.Desktop.Agent;

/// <summary>
/// Reads the provider metadata used by the installed Codex CLI. Secrets are
/// returned only for immediate migration into SecureStorage.
/// </summary>
public sealed record CodexProviderImport(
    string Name,
    string BaseUrl,
    string Model,
    int ContextWindow,
    string? ApiKey,
    bool RequiresOpenAiAuth);

public static class CodexUserConfig
{
    public static string DefaultPath
    {
        get
        {
            var home = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (string.IsNullOrWhiteSpace(home))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            return Path.Combine(home, "config.toml");
        }
    }

    public static string? TryGetCliPath(string? path = null)
    {
        var configPath = string.IsNullOrWhiteSpace(path) ? DefaultPath : Path.GetFullPath(path);
        if (!File.Exists(configPath)) return null;
        try
        {
            foreach (var sourceLine in File.ReadLines(configPath))
            {
                var line = sourceLine.Trim();
                if (!line.StartsWith("CODEX_CLI_PATH", StringComparison.OrdinalIgnoreCase)) continue;
                var separator = line.IndexOf('=');
                if (separator <= 0) continue;
                var value = Unquote(line[(separator + 1)..].Trim());
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    public static CodexProviderImport? TryLoad(string? path = null)
    {
        var configPath = string.IsNullOrWhiteSpace(path) ? DefaultPath : Path.GetFullPath(path);
        if (!File.Exists(configPath)) return null;

        try
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var modelProvider = string.Empty;
            var model = string.Empty;
            var contextWindow = 0;
            var selectedSection = string.Empty;

            foreach (var sourceLine in File.ReadLines(configPath))
            {
                var line = sourceLine.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    selectedSection = line[1..^1].Trim();
                    continue;
                }

                var separator = line.IndexOf('=');
                if (separator <= 0) continue;
                var key = line[..separator].Trim();
                var value = Unquote(line[(separator + 1)..].Trim());
                if (selectedSection.Length == 0)
                {
                    if (key.Equals("model_provider", StringComparison.OrdinalIgnoreCase)) modelProvider = value;
                    else if (key.Equals("model", StringComparison.OrdinalIgnoreCase)) model = value;
                    else if (key.Equals("model_context_window", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out contextWindow);
                }
                else if (selectedSection.Equals($"model_providers.{modelProvider}", StringComparison.OrdinalIgnoreCase) ||
                    selectedSection.Equals($"model_providers.'{modelProvider}'", StringComparison.OrdinalIgnoreCase) ||
                    selectedSection.Equals($"model_providers.\"{modelProvider}\"", StringComparison.OrdinalIgnoreCase))
                {
                    values[key] = value;
                }
            }

            if (string.IsNullOrWhiteSpace(modelProvider) || values.Count == 0) return null;
            var baseUrl = values.GetValueOrDefault("base_url");
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                return null;

            var name = values.GetValueOrDefault("name");
            return new CodexProviderImport(
                string.IsNullOrWhiteSpace(name) ? modelProvider : name,
                baseUrl.TrimEnd('/'),
                model,
                contextWindow,
                values.GetValueOrDefault("experimental_bearer_token") is { Length: > 0 } token ? token : null,
                string.Equals(values.GetValueOrDefault("requires_openai_auth"), "true", StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string Unquote(string value)
    {
        var comment = value.IndexOf(" #", StringComparison.Ordinal);
        if (comment >= 0) value = value[..comment].TrimEnd();
        if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
        {
            value = value[1..^1];
            value = value.Replace("\\\"", "\"").Replace("\\\\", "\\");
        }
        return value.Trim();
    }
}
