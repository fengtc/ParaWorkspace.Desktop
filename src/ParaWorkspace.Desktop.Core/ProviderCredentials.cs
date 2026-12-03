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

    private static string EndpointKey(ProviderProfile provider)
    {
        var fingerprint = SHA256.HashData(Encoding.UTF8.GetBytes(provider.BaseUrl.Trim().TrimEnd('/')));
        return $"provider:{provider.Id}:{Convert.ToHexString(fingerprint)}:api-key";
    }
}
