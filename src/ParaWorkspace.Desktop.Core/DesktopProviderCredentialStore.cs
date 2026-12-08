namespace ParaWorkspace.Desktop.Core;

/// <summary>Windows 桌面端和正式 Web 端共享按接入点隔离的模型商密钥。</summary>
public sealed class DesktopProviderCredentialStore(ISecureCredentialStore shared, ISecureCredentialStore desktop)
    : ISecureCredentialStore
{
    public Task SetAsync(string key, string value, CancellationToken ct = default) =>
        (ProviderCredentials.IsEndpointKey(key) ? shared : desktop).SetAsync(key, value, ct);

    public Task<string?> GetAsync(string key, CancellationToken ct = default) =>
        (ProviderCredentials.IsEndpointKey(key) ? shared : desktop).GetAsync(key, ct);

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        await desktop.RemoveAsync(key, ct);
        if (ProviderCredentials.IsEndpointKey(key)) await shared.RemoveAsync(key, ct);
    }

    public async Task ImportAsync(IReadOnlyList<ProviderProfile> providers,
        IReadOnlyList<AgentProviderProfile> bindings, CancellationToken ct = default)
    {
        foreach (var provider in providers)
        {
            // 先沿用桌面端已有的升级逻辑，把早期仅按 ID 保存的凭据绑定到当前接入点。
            await ProviderCredentials.ScopeLegacyAsync(desktop, provider, ct);
            var slot = ProviderCredentials.EndpointKey(provider);
            if (!string.IsNullOrWhiteSpace(await shared.GetAsync(slot, ct))) continue;
            var value = await desktop.GetAsync(slot, ct);
            if (string.IsNullOrWhiteSpace(value))
            {
                foreach (var binding in bindings.Where(b => b.IsDefault && b.ModelProviderId == provider.Id
                    && b.AgentKind is AgentKind.Codex or AgentKind.Claude
                    && string.Equals(b.BaseUrl.TrimEnd('/'), provider.BaseUrl.TrimEnd('/'), StringComparison.Ordinal)))
                {
                    value = await ProviderCredentials.ReadAgentAsync(desktop, binding, ct);
                    if (!string.IsNullOrWhiteSpace(value)) break;
                }
            }
            if (!string.IsNullOrWhiteSpace(value)) await shared.SetAsync(slot, value, ct);
        }
    }
}
