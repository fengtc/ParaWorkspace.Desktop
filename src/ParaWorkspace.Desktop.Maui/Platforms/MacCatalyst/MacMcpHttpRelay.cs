using System.Net;
using System.Net.Sockets;
using ParaWorkspace.Desktop.Agent;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Maui;

// Mac Catalyst has no ASP.NET Core runtime pack. Keep the protected MCP
// endpoint on loopback and reuse the same authorization and forwarding code.
internal sealed class MacMcpHttpRelay(IWorkspaceRepository repository, ISecureCredentialStore credentials) : IMcpHttpRelay
{
    private readonly McpRelayRequests requests = new(repository, credentials);
    private readonly CancellationTokenSource stopping = new();
    private readonly object sync = new();
    private HttpListener? listener;
    private Task? acceptLoop;
    private readonly HashSet<Task> active = [];

    public Task<(string Url, string Token)> BindAsync(McpServerRecord server, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (sync)
        {
            stopping.Token.ThrowIfCancellationRequested();
            if (listener is null)
            {
                listener = Listen();
                acceptLoop = AcceptAsync(listener, stopping.Token);
            }
            var path = $"/mcp/{server.Id:D}/{server.UpdatedAt.UtcTicks}";
            return Task.FromResult((listener.Prefixes.Single().TrimEnd('/') + path, requests.Token(path)));
        }
    }

    private static HttpListener Listen()
    {
        for (var attempt = 0; ; attempt++)
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            var server = new HttpListener();
            server.Prefixes.Add($"http://127.0.0.1:{port}/");
            try { server.Start(); return server; }
            catch (HttpListenerException) when (attempt < 4) { server.Close(); }
            catch { server.Close(); throw; }
        }
    }

    private async Task AcceptAsync(HttpListener server, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var context = await server.GetContextAsync().ConfigureAwait(false);
                var task = ForwardAsync(context, ct);
                lock (sync) active.Add(task);
                _ = task.ContinueWith(t => { lock (sync) active.Remove(t); },
                    CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
    }

    private async Task ForwardAsync(HttpListenerContext context, CancellationToken ct)
    {
        var req = context.Request;
        try
        {
            var headers = req.Headers.AllKeys.OfType<string>().Select(key =>
                KeyValuePair.Create(key, req.Headers.GetValues(key) ?? []));
            using var result = await requests.SendAsync(req.HttpMethod, req.Url!.AbsolutePath, req.Headers["Origin"] is not null,
                req.Headers["Authorization"] ?? "", req.ContentType, req.InputStream, headers, ct).ConfigureAwait(false);
            context.Response.StatusCode = (int)result.StatusCode;
            foreach (var header in result.Headers.Where(h => h.Key.StartsWith("Mcp-", StringComparison.OrdinalIgnoreCase)))
                context.Response.Headers[header.Key] = string.Join(", ", header.Value);
            if (result.IsSuccessStatusCode && result.StatusCode != HttpStatusCode.NoContent)
            {
                context.Response.ContentType = result.Content.Headers.ContentType?.ToString();
                context.Response.SendChunked = true;
                await result.Content.CopyToAsync(context.Response.OutputStream, ct).ConfigureAwait(false);
            }
            context.Response.Close();
        }
        catch { context.Response.Abort(); }
    }

    public async ValueTask DisposeAsync()
    {
        stopping.Cancel();
        lock (sync) listener?.Close();
        if (acceptLoop is not null) await acceptLoop.ConfigureAwait(false);
        Task[] pending;
        lock (sync) pending = active.ToArray();
        await Task.WhenAll(pending).ConfigureAwait(false);
        requests.Dispose();
        stopping.Dispose();
    }
}
