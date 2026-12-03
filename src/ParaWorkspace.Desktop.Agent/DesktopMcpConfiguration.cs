using System.Runtime.InteropServices;
using System.Text.Json;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Agent;

internal static class DesktopMcpConfiguration
{
    public static string ServerName(McpServerRecord server) => $"pw_{server.Id:N}";

    public static async Task AppendAsync(IEnumerable<McpServerRecord> servers, McpHttpRelay relay,
        List<string> arguments, Dictionary<string, string?> environment, CancellationToken ct)
    {
        foreach (var server in servers.Where(s => s.Enabled))
        {
            var name = ServerName(server);
            string transport;
            if (McpEndpoints.IsHttp(server.Transport))
            {
                if (ProviderEndpoints.IsValid(server.Endpoint) && string.IsNullOrWhiteSpace(server.CredentialReference))
                    transport = $"url={Quote(server.Endpoint)}";
                else
                {
                    var binding = await relay.BindAsync(server, ct);
                    var variable = $"PW_MCP_{server.Id:N}_TOKEN";
                    environment[variable] = binding.Token;
                    transport = $"url={Quote(binding.Url)}, bearer_token_env_var={Quote(variable)}";
                }
            }
            else if (server.Transport == "stdio")
            {
                var argv = SplitCommand(server.Endpoint);
                transport = $"command={Quote(argv[0])}, args=[{string.Join(", ", argv.Skip(1).Select(Quote))}]";
            }
            else throw new InvalidOperationException("不支持该 MCP 传输方式。");
            arguments.Add("-c");
            arguments.Add($"mcp_servers.{name}={{{transport}}}");
        }
    }

    private static string Quote(string value) => JsonSerializer.Serialize(value);

    private static string[] SplitCommand(string command)
    {
        command = command.Trim();
        if (command.Length == 0) throw new InvalidOperationException("请填写 stdio MCP 启动命令。");
        if (File.Exists(command)) return [command];
        var argv = CommandLineToArgvW(command, out var count);
        if (argv == IntPtr.Zero) throw new InvalidOperationException("无法解析 stdio MCP 启动命令。");
        try
        {
            return Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!).ToArray();
        }
        finally { LocalFree(argv); }
    }

    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CommandLineToArgvW(string command, out int count);
    [DllImport("kernel32", ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr handle);
}
