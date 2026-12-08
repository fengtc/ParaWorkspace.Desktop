using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Agent;

// Keep signed URLs out of the Codex command line, diagnostics and thread configuration.
public sealed class McpHttpRelay(IWorkspaceRepository repository, ISecureCredentialStore credentials) : IMcpHttpRelay
{
    private readonly SemaphoreSlim gate = new(1);
    private readonly McpRelayRequests requests = new(repository, credentials);
    private WebApplication? host;

    public async Task<(string Url, string Token)> BindAsync(McpServerRecord server, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (host is null)
            {
                var builder = WebApplication.CreateSlimBuilder();
                builder.Configuration.Sources.Clear();
                builder.Logging.ClearProviders();
                builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
                var app = builder.Build();
                app.MapMethods("/mcp/{id:guid}/{revision:long}", ["GET", "POST", "DELETE"], ForwardAsync);
                try { await app.StartAsync(ct); }
                catch { await app.DisposeAsync(); throw; }
                host = app;
            }
            var path = $"/mcp/{server.Id:D}/{server.UpdatedAt.UtcTicks}";
            return (host.Urls.Single() + path, requests.Token(path));
        }
        finally { gate.Release(); }
    }

    private async Task ForwardAsync(HttpContext context)
    {
        var request = context.Request;
        var ct = context.RequestAborted;
        try
        {
            using var result = await requests.SendAsync(request.Method, request.Path.Value!, request.Headers.ContainsKey("Origin"),
                request.Headers.Authorization.ToString(), request.ContentType, request.Body,
                request.Headers.Select(h => KeyValuePair.Create(h.Key, h.Value.OfType<string>().ToArray())), ct);
            context.Response.StatusCode = (int)result.StatusCode;
            // A provider's error body can echo its signed URL.
            if (!result.IsSuccessStatusCode) return;
            context.Response.ContentType = result.Content.Headers.ContentType?.ToString();
            foreach (var header in result.Headers.Where(h => h.Key.StartsWith("Mcp-", StringComparison.OrdinalIgnoreCase)))
                context.Response.Headers[header.Key] = header.Value.ToArray();
            if (result.StatusCode != HttpStatusCode.NoContent)
                await result.Content.CopyToAsync(context.Response.Body, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!context.Response.HasStarted) context.Response.StatusCode = 502;
            else context.Abort();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (host is not null) await host.DisposeAsync();
        requests.Dispose();
        gate.Dispose();
    }
}
