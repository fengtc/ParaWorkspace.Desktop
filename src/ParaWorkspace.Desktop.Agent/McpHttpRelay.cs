using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Agent;

// Keep signed URLs out of the Codex command line, diagnostics and thread configuration.
public sealed class McpHttpRelay(IWorkspaceRepository repository, ISecureCredentialStore credentials) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private readonly byte[] signingKey = RandomNumberGenerator.GetBytes(32);
    private readonly HttpClient upstream = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = Timeout.InfiniteTimeSpan };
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
            return (host.Urls.Single() + path, Token(path));
        }
        finally { gate.Release(); }
    }

    private string Token(string path) =>
        Convert.ToHexString(HMACSHA256.HashData(signingKey, Encoding.UTF8.GetBytes(path)));

    private async Task ForwardAsync(HttpContext context)
    {
        var request = context.Request;
        var expected = "Bearer " + Token(request.Path.Value!);
        if (request.Headers.ContainsKey("Origin") || !CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(request.Headers.Authorization.ToString())))
        {
            context.Response.StatusCode = 403;
            return;
        }
        var ct = context.RequestAborted;
        var id = Guid.Parse((string)request.RouteValues["id"]!);
        var server = (await repository.ListMcpServersAsync(ct)).FirstOrDefault(s => s.Id == id && s.Enabled &&
            s.UpdatedAt.UtcTicks.ToString() == (string?)request.RouteValues["revision"] && McpEndpoints.IsHttp(s.Transport));
        if (server is null) { context.Response.StatusCode = 404; return; }
        try
        {
            var endpoint = await McpEndpoints.ResolveAsync(server, credentials, ct);
            using var message = new HttpRequestMessage(new HttpMethod(request.Method), endpoint);
            if (HttpMethods.IsPost(request.Method))
            {
                message.Content = new StreamContent(request.Body);
                message.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(request.ContentType ?? "application/json");
            }
            foreach (var header in request.Headers.Where(h => h.Key.StartsWith("Mcp-", StringComparison.OrdinalIgnoreCase)
                || h.Key is "Accept" or "Last-Event-ID"))
                message.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
            if (!string.IsNullOrWhiteSpace(server.CredentialReference))
            {
                var bearer = await credentials.GetAsync(server.CredentialReference, ct);
                if (string.IsNullOrWhiteSpace(bearer)) { context.Response.StatusCode = 401; return; }
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            }
            using var result = await upstream.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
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
        upstream.Dispose();
        gate.Dispose();
    }
}
