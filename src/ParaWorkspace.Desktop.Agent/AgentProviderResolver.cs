using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Agent;

public sealed record ResolvedAgentProvider(ProviderProfile? Profile, AgentProviderProfile? AgentProfile, string? ApiKey);

public static class AgentProviderResolver
{
    public static string ResolveModel(ConversationRecord conversation, ProviderProfile provider)
    {
        if (conversation.ModelProviderProfileId is { } id && id != provider.Id)
            throw new InvalidOperationException("模型商绑定已变更，请重新选择模型。");
        if (string.IsNullOrWhiteSpace(conversation.Model)) return provider.AvailableModels.FirstOrDefault() ?? "";
        if (provider.AvailableModels.Contains(conversation.Model, StringComparer.Ordinal)) return conversation.Model;
        throw new InvalidOperationException("所选模型已从当前模型商移除，请重新选择模型。");
    }

    public static async Task<ResolvedAgentProvider> ResolveForAgentAsync(
        IWorkspaceRepository repository,
        ISecureCredentialStore credentials,
        AgentKind agentKind,
        bool importUserConfig,
        string? userConfigPath,
        string? fallbackModel,
        CancellationToken cancellationToken = default)
    {
        var agentProviders = await repository.ListAgentProvidersAsync(cancellationToken).ConfigureAwait(false);
        var configured = agentProviders.Where(x => x.AgentKind == agentKind && x.ModelProviderId != Guid.Empty)
            .OrderByDescending(x => x.IsDefault).FirstOrDefault();
        if (configured is not null)
        {
            var provider = (await repository.ListProvidersAsync(cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(x => x.Id == configured.ModelProviderId);
            if (provider is null) throw new InvalidOperationException("绑定的模型商已删除，请在 Agent 设置中重新绑定。");
            var apiKey = await ProviderCredentials.ReadAsync(credentials, provider, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(apiKey) &&
                string.Equals(configured.BaseUrl.TrimEnd('/'), provider.BaseUrl.TrimEnd('/'), StringComparison.Ordinal))
            {
                // 旧版本可能只在同一接入点的 Agent 凭据槽中保存过密钥。
                apiKey = await ProviderCredentials.ReadAgentAsync(credentials, configured, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(apiKey))
                    await ProviderCredentials.SaveAsync(credentials, provider, apiKey, cancellationToken).ConfigureAwait(false);
            }
            return new(provider, configured, apiKey);
        }
        if (agentKind == AgentKind.Claude)
            throw new InvalidOperationException("请在 Agent 设置中为通用直连绑定模型商。");
        return await ResolveAsync(repository, credentials, importUserConfig, userConfigPath, fallbackModel, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<ResolvedAgentProvider> ResolveAsync(
        IWorkspaceRepository repository,
        ISecureCredentialStore credentials,
        bool importUserConfig,
        string? userConfigPath,
        string? fallbackModel,
        CancellationToken cancellationToken = default)
    {
        var providers = await repository.ListProvidersAsync(cancellationToken).ConfigureAwait(false);
        var provider = providers.FirstOrDefault(x => x.IsDefault) ?? providers.FirstOrDefault();
        if (importUserConfig)
        {
            var imported = CodexUserConfig.TryLoad(userConfigPath);
            if (imported is not null && ShouldImport(provider))
            {
                provider = new ProviderProfile(
                    provider?.Id ?? Guid.NewGuid(), imported.Name, imported.BaseUrl,
                    string.IsNullOrWhiteSpace(imported.Model) ? fallbackModel ?? "" : imported.Model,
                    "medium", imported.ContextWindow, true, 2, 600, true, DateTimeOffset.UtcNow,
                    string.IsNullOrWhiteSpace(imported.Model) ? null : [imported.Model]);
                await repository.SaveProviderAsync(provider, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(imported.ApiKey) &&
                    await ProviderCredentials.ReadAsync(credentials, provider, cancellationToken).ConfigureAwait(false) is null)
                    await ProviderCredentials.SaveAsync(credentials, provider, imported.ApiKey, cancellationToken).ConfigureAwait(false);
            }
        }

        var apiKey = provider is null
            ? null
            : await ProviderCredentials.ReadAsync(credentials, provider, cancellationToken).ConfigureAwait(false);
        return new(provider, null, apiKey);
    }

    private static bool ShouldImport(ProviderProfile? provider) => provider is null ||
        string.Equals(provider.Name, "默认 Provider", StringComparison.OrdinalIgnoreCase) ||
        provider.BaseUrl.TrimEnd('/').Equals("https://api.openai.com/v1", StringComparison.OrdinalIgnoreCase);
}
