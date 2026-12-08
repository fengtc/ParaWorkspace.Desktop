using Microsoft.Extensions.Logging;
using ParaWorkspace.Desktop.Agent;
using ParaWorkspace.Desktop.Core;
using ParaWorkspace.Desktop.Infrastructure;

namespace ParaWorkspace.Desktop.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder(); builder.UseMauiApp<App>().ConfigureFonts(f => f.AddFont("OpenSans-Regular.ttf", "OpenSansRegular")); builder.Services.AddMauiBlazorWebView();
#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools(); builder.Logging.AddDebug();
#endif
        builder.Services.AddDesktopInfrastructure(builder.Configuration);
        builder.Services.AddSingleton(new CodexRuntimeOptions());
        DesktopPlatform.Register(builder);
        builder.Services.AddSingleton<CodexDesktopRuntime>();
        builder.Services.AddSingleton(new MessagesRuntimeOptions());
        builder.Services.AddSingleton<MessagesDesktopRuntime>();
        builder.Services.AddSingleton<IAgentRuntime>(services => services.GetRequiredService<CodexDesktopRuntime>());
        builder.Services.AddSingleton<AgentRuntimeRegistry>(services =>
        {
            var registry = new AgentRuntimeRegistry();
            registry.Register(AgentKind.Codex, services.GetRequiredService<CodexDesktopRuntime>());
            registry.Register(AgentKind.Claude, services.GetRequiredService<MessagesDesktopRuntime>());
            return registry;
        });
        builder.Services.AddSingleton<AgentRunCoordinator>(services => new AgentRunCoordinator(
            services.GetRequiredService<AgentRuntimeRegistry>(),
            services.GetService<ParaWorkspace.Desktop.Infrastructure.IAgentPersistenceStore>(),
            maxConcurrency: 3));
        return builder.Build();
    }

}

public sealed class MauiSecureCredentialStore : ISecureCredentialStore
{
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) => SecureStorage.Default.SetAsync(key, value);
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => SecureStorage.Default.GetAsync(key);
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) { SecureStorage.Default.Remove(key); return Task.CompletedTask; }
}


