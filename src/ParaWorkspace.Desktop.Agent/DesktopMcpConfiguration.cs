using System.Runtime.InteropServices;
using System.Text.Json;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Agent;

internal static class DesktopMcpConfiguration
{
    public static string ServerName(McpServerRecord server) => $"pw_{server.Id:N}";

    public static async Task AppendAsync(IEnumerable<McpServerRecord> servers, IMcpHttpRelay relay,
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
        if (!OperatingSystem.IsWindows()) return SplitUnixCommand(command);
        var argv = CommandLineToArgvW(command, out var count);
        if (argv == IntPtr.Zero) throw new InvalidOperationException("无法解析 stdio MCP 启动命令。");
        try
        {
            return Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!).ToArray();
        }
        finally { LocalFree(argv); }
    }

    internal static string[] SplitUnixCommand(string command)
    {
        var args = new List<string>();
        var value = new System.Text.StringBuilder();
        var quote = '\0';
        var started = false;
        for (var i = 0; i < command.Length; i++)
        {
            var ch = command[i];
            if (quote == '\0' && char.IsWhiteSpace(ch))
            {
                if (started) args.Add(value.ToString());
                value.Clear();
                started = false;
                continue;
            }
            started = true;
            if (ch == quote) { quote = '\0'; continue; }
            if (quote == '\0' && ch is '\'' or '"') { quote = ch; continue; }
            if (ch == '\\' && quote != '\'')
            {
                if (++i == command.Length) throw new FormatException("MCP 命令末尾的转义不完整。");
                if (quote == '"' && command[i] is not ('"' or '\\' or '$' or '`')) value.Append('\\');
                ch = command[i];
            }
            value.Append(ch);
        }
        if (quote != '\0') throw new FormatException("MCP 命令的引号未闭合。");
        if (started) args.Add(value.ToString());
        if (args.Count == 0 || args[0].Length == 0) throw new FormatException("MCP 程序名为空。");
        return args.ToArray();
    }

    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CommandLineToArgvW(string command, out int count);
    [DllImport("kernel32", ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr handle);
}
