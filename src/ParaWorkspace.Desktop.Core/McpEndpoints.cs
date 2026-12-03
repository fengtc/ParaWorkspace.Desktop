using System.Security.Cryptography;
using System.Text;

namespace ParaWorkspace.Desktop.Core;

public static class McpEndpoints
{
    private const string Marker = "#pw-mcp-";
    public static bool IsHttp(string transport) => transport is "http" or "sse";
    public static bool HasQuery(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https" && uri.Query.Length > 0;
    public static string Display(string value) => value.Contains(Marker, StringComparison.Ordinal)
        ? value[..value.IndexOf(Marker, StringComparison.Ordinal)] + "?…" : value;

    public static async Task<string> ProtectAsync(Guid id, string value, ISecureCredentialStore? store, CancellationToken ct)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            uri.UserInfo.Length != 0 || (uri.Fragment.Length != 0 && !IsReference(uri)))
            throw new InvalidOperationException("请输入有效的 HTTP(S) MCP 地址。");
        if (uri.Query.Length == 0) return value;
        if (uri.Fragment.Length != 0 || store is null) throw new InvalidOperationException("无法安全保存 MCP 地址。");
        var publicUri = uri.GetLeftPart(UriPartial.Path) + Marker + Guid.NewGuid().ToString("N");
        await store.SetAsync(Key(id, publicUri), uri.Query, ct);
        return publicUri;
    }

    public static async Task<Uri> ResolveAsync(McpServerRecord server, ISecureCredentialStore store, CancellationToken ct)
    {
        var uri = new Uri(server.Endpoint);
        if (!IsReference(uri)) return uri;
        var query = await store.GetAsync(Key(server.Id, server.Endpoint), ct);
        if (string.IsNullOrEmpty(query)) throw new InvalidOperationException("请重新保存带凭据的 MCP 地址。");
        return new Uri(uri.GetLeftPart(UriPartial.Path) + query);
    }

    private static bool IsReference(Uri uri) => uri.Fragment.StartsWith(Marker, StringComparison.Ordinal)
        && Guid.TryParseExact(uri.Fragment[Marker.Length..], "N", out _);
    private static string Key(Guid id, string uri) =>
        $"mcp-url:{id:N}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri)))}";
}
