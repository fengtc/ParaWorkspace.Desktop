using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Agent;

public interface IMcpHttpRelay : IAsyncDisposable
{
    Task<(string Url, string Token)> BindAsync(McpServerRecord server, CancellationToken ct);
}

public sealed class McpRelayRequests(IWorkspaceRepository repository, ISecureCredentialStore credentials) : IDisposable
{
    private readonly byte[] signingKey = RandomNumberGenerator.GetBytes(32);
    private readonly HttpClient upstream = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = Timeout.InfiniteTimeSpan };

    public string Token(string path) => Convert.ToHexString(HMACSHA256.HashData(signingKey, Encoding.UTF8.GetBytes(path)));

    public async Task<HttpResponseMessage> SendAsync(string method, string path, bool hasOrigin, string authorization,
        string? contentType, Stream body, IEnumerable<KeyValuePair<string, string[]>> headers, CancellationToken ct)
    {
        if (hasOrigin || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes("Bearer " + Token(path)),
                Encoding.UTF8.GetBytes(authorization))) return new(HttpStatusCode.Forbidden);
        if (method is not ("GET" or "POST" or "DELETE")) return new(HttpStatusCode.MethodNotAllowed);
        var parts = path.Split('/');
        if (parts.Length != 4 || parts[1] != "mcp" || !Guid.TryParse(parts[2], out var id)
            || !long.TryParse(parts[3], out var revision)) return new(HttpStatusCode.NotFound);
        var server = (await repository.ListMcpServersAsync(ct)).FirstOrDefault(s => s.Id == id && s.Enabled &&
            s.UpdatedAt.UtcTicks == revision && McpEndpoints.IsHttp(s.Transport));
        if (server is null) return new(HttpStatusCode.NotFound);
        using var message = new HttpRequestMessage(new HttpMethod(method), await McpEndpoints.ResolveAsync(server, credentials, ct));
        if (method == "POST")
        {
            message.Content = new StreamContent(body);
            message.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType ?? "application/json");
        }
        foreach (var header in headers.Where(h => h.Key.StartsWith("Mcp-", StringComparison.OrdinalIgnoreCase)
            || h.Key.Equals("Accept", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("Last-Event-ID", StringComparison.OrdinalIgnoreCase)))
            message.Headers.TryAddWithoutValidation(header.Key, header.Value);
        if (!string.IsNullOrWhiteSpace(server.CredentialReference))
        {
            var bearer = await credentials.GetAsync(server.CredentialReference, ct);
            if (string.IsNullOrWhiteSpace(bearer)) return new(HttpStatusCode.Unauthorized);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }
        return await upstream.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    public void Dispose() => upstream.Dispose();
}
