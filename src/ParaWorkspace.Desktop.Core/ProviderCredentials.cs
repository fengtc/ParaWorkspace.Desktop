using System.Security.Cryptography;
using System.Text;

namespace ParaWorkspace.Desktop.Core;

public static class ProviderCredentials
{
    public static async Task<string?> ReadAsync(ISecureCredentialStore store, ProviderProfile provider, CancellationToken ct = default)
        => await store.GetAsync(EndpointKey(provider), ct) ?? await store.GetAsync(LegacyKey(provider.Id), ct);

    public static Task SaveAsync(ISecureCredentialStore store, ProviderProfile provider, string key, CancellationToken ct = default)
        => store.SetAsync(EndpointKey(provider), key, ct);

    public static async Task ScopeLegacyAsync(ISecureCredentialStore store, ProviderProfile provider, CancellationToken ct = default)
    {
        var legacyKey = LegacyKey(provider.Id);
        if (await store.GetAsync(legacyKey, ct) is not { Length: > 0 } value) return;
        if (await store.GetAsync(EndpointKey(provider), ct) is null)
            await SaveAsync(store, provider, value, ct);
        await store.RemoveAsync(legacyKey, ct);
    }

    private static string LegacyKey(Guid providerId) => $"provider:{providerId}:api-key";

    public static bool IsEndpointKey(string key)
    {
        var parts = key.Split(':');
        return parts.Length == 4 && parts[0] == "provider" && Guid.TryParseExact(parts[1], "D", out _)
            && parts[2].Length == 64 && parts[2].All(char.IsAsciiHexDigit) && parts[3] == "api-key";
    }

    internal static string EndpointKey(ProviderProfile provider)
    {
        var fingerprint = SHA256.HashData(Encoding.UTF8.GetBytes(provider.BaseUrl.Trim().TrimEnd('/')));
        return $"provider:{provider.Id}:{Convert.ToHexString(fingerprint)}:api-key";
    }

    public static Task<string?> ReadAgentAsync(ISecureCredentialStore store, AgentProviderProfile provider, CancellationToken ct = default) =>
        store.GetAsync(AgentKey(provider), ct);

    public static Task SaveAgentAsync(ISecureCredentialStore store, AgentProviderProfile provider, string key, CancellationToken ct = default) =>
        store.SetAsync(AgentKey(provider), key, ct);

    private static string AgentKey(AgentProviderProfile provider)
    {
        var fingerprint = SHA256.HashData(Encoding.UTF8.GetBytes(provider.BaseUrl.Trim().TrimEnd('/')));
        return $"agent-provider:{provider.AgentKind}:{provider.Id}:{Convert.ToHexString(fingerprint)}:api-key";
    }
}
