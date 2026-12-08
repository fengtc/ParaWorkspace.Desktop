using ParaWorkspace.Desktop.Agent;
using ParaWorkspace.Desktop.Core;
using ParaWorkspace.Desktop.Infrastructure;

namespace ParaWorkspace.Desktop.Maui;

internal static class DesktopPlatform
{
    public static void Register(MauiAppBuilder builder)
    {
        builder.Services.AddSingleton(new CodexExecutableDiscovery(() =>
        {
            var configured = CodexUserConfig.TryGetCliPath();
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
            try
            {
                var manager = new global::Windows.Management.Deployment.PackageManager();
                var package = manager.FindPackagesForUser("", "OpenAI.Codex_2p2nqsd0c76g0")
                    .FirstOrDefault(p => !p.IsResourcePackage);
                return package is null ? null : Path.Combine(package.InstalledLocation.Path, "app", "resources", "codex.exe");
            }
            catch (Exception) when (OperatingSystem.IsWindows()) { return null; }
        }));
        builder.Services.AddSingleton<ISecureCredentialStore>(_ => new DesktopProviderCredentialStore(
            new WindowsCredentialStore("Production"), new MauiSecureCredentialStore()));
        builder.Services.AddSingleton<IProjectPicker, WindowsProjectPicker>();
        builder.Services.AddSingleton<IMcpHttpRelay, McpHttpRelay>();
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

