using ParaWorkspace.Desktop.Agent;
using ParaWorkspace.Desktop.Core;
using UIKit;
using UniformTypeIdentifiers;

namespace ParaWorkspace.Desktop.Maui;

internal static class DesktopPlatform
{
    public static void Register(MauiAppBuilder builder)
    {
        // Finder does not usually inherit the user's interactive shell PATH.
        var path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Concat(new[] { "/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", "/bin" }).Distinct();
        Environment.SetEnvironmentVariable("PATH", string.Join(":", path));
        builder.Services.AddSingleton(new CodexExecutableDiscovery(() => CodexUserConfig.TryGetCliPath()));
        builder.Services.AddSingleton<ISecureCredentialStore, MauiSecureCredentialStore>();
        builder.Services.AddSingleton<IProjectPicker, MacProjectPicker>();
        builder.Services.AddSingleton<IMcpHttpRelay, MacMcpHttpRelay>();
    }
}

internal sealed class MacProjectPicker : IProjectPicker
{
    public Task<string?> PickFolderAsync(CancellationToken cancellationToken = default) =>
        MainThread.InvokeOnMainThreadAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var presenter = Platform.GetCurrentUIViewController() ?? throw new InvalidOperationException("无法取得项目选择窗口。");
            using var picker = new UIDocumentPickerViewController([UTTypes.Folder]) { AllowsMultipleSelection = false, ModalInPresentation = true };
            var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            picker.DidPickDocumentAtUrls += (_, args) => result.TrySetResult(args.Urls.FirstOrDefault()?.Path);
            picker.WasCancelled += (_, _) => result.TrySetResult(null);
            await presenter.PresentViewControllerAsync(picker, true);
            try { return await result.Task.WaitAsync(cancellationToken); }
            finally { if (picker.PresentingViewController is not null) await picker.DismissViewControllerAsync(true); }
        });
}
