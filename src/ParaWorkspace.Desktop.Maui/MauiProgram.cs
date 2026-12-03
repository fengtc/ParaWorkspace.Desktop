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
        builder.Services.AddSingleton(new CodexExecutableDiscovery(() =>
        {
            var bundled = Path.Combine(AppContext.BaseDirectory, "runtime", "codex.exe");
            if (File.Exists(bundled)) return bundled;
            var manager = new global::Windows.Management.Deployment.PackageManager();
            var package = manager.FindPackagesForUser("", "OpenAI.Codex_2p2nqsd0c76g0")
                .FirstOrDefault(p => !p.IsResourcePackage);
            return package is null ? null : Path.Combine(package.InstalledLocation.Path, "app", "resources", "codex.exe");
        }));
        builder.Services.AddSingleton<IAgentRuntime, CodexDesktopRuntime>();
        builder.Services.AddSingleton<ISecureCredentialStore, MauiSecureCredentialStore>();
        builder.Services.AddSingleton<IProjectPicker, WindowsProjectPicker>();
        return builder.Build();
    }

}

public sealed class WindowsProjectPicker : IProjectPicker
{
    public async Task<string?> PickFolderAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var picker = new Windows.Storage.Pickers.FolderPicker();
        picker.FileTypeFilter.Add("*");
        var mauiWindow = Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()
            ?? throw new InvalidOperationException("桌面窗口尚未初始化");
        if (mauiWindow.Handler?.PlatformView is not Microsoft.UI.Xaml.Window nativeWindow)
            throw new InvalidOperationException("无法取得 Windows 原生窗口句柄");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(nativeWindow));
        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }
}

public sealed class MauiSecureCredentialStore : ISecureCredentialStore
{
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) => SecureStorage.Default.SetAsync(key, value);
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => SecureStorage.Default.GetAsync(key);
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) { SecureStorage.Default.Remove(key); return Task.CompletedTask; }
}


