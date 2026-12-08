using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Agent;

public sealed class MessagesDesktopRuntime(
    MessagesRuntimeOptions options,
    IWorkspaceRepository repository,
    ISecureCredentialStore credentials) : IAgentRuntime
{
    private readonly ConcurrentDictionary<Guid, RuntimeSession> sessions = new();
    private static readonly HttpClient DirectHttpClient = new() { Timeout = TimeSpan.FromMinutes(10) };

    public Task ConfigureAsync(string? executablePath, string? defaultModel, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public async Task<AgentSession> EnsureSessionAsync(
        ConversationRecord conversation,
        string workingDirectory,
        CancellationToken cancellationToken = default,
        AgentTurnOptions? turnOptions = null)
    {
        var fullPath = Path.GetFullPath(workingDirectory);
        if (!Directory.Exists(fullPath)) throw new DirectoryNotFoundException($"通用直连 工作目录不存在：{fullPath}");
        var resolved = await ResolveConnectionAsync(cancellationToken).ConfigureAwait(false);
        var provider = resolved.Profile!;
        var model = AgentProviderResolver.ResolveModel(conversation, provider);
        if (string.IsNullOrWhiteSpace(model)) throw new InvalidOperationException("请选择可用模型。");
        var runtimeSession = sessions.GetOrAdd(conversation.Id, _ => new RuntimeSession());
        await runtimeSession.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var id = $"direct:{conversation.Id:N}";
            runtimeSession.DirectBaseUrl = provider.BaseUrl.TrimEnd('/');
            runtimeSession.DirectApiKey = resolved.ApiKey;
            runtimeSession.WorkingDirectory = fullPath;
            if (conversation.NativeSessionId != id)
                await repository.SetCodexThreadAsync(conversation.Id, id, cancellationToken).ConfigureAwait(false);
            return new AgentSession(conversation.Id, id, fullPath, model, turnOptions, provider.ReasoningModeFor(model));
        }
        finally { runtimeSession.Gate.Release(); }
    }

    private async Task<ResolvedAgentProvider> ResolveConnectionAsync(CancellationToken ct)
    {
        var resolved = await AgentProviderResolver.ResolveForAgentAsync(repository, credentials, AgentKind.Claude,
            false, null, null, ct).ConfigureAwait(false);
        if (resolved.AgentProfile is null || resolved.Profile is null)
            throw new InvalidOperationException("请在 Agent 设置中为通用直连绑定模型商。");
        if (!string.Equals(resolved.AgentProfile.WireApi, "anthropic", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("通用直连需要 Messages 接口。请在设置中重新绑定支持 Messages 的模型商。");
        if (!ProviderEndpoints.IsValid(resolved.Profile.BaseUrl))
            throw new InvalidOperationException("请在模型商管理中填写有效的接入点。");
        if (string.IsNullOrWhiteSpace(resolved.ApiKey))
            throw new InvalidOperationException("通用直连缺少 API Key，请在模型商管理中保存。");
        return resolved;
    }

    private static async Task<System.Text.Json.Nodes.JsonArray> BuildMessageContentAsync(
        string prompt, IReadOnlyList<AgentAttachment>? attachments, SkillInfo? skill, CancellationToken cancellationToken)
    {
        var content = new System.Text.Json.Nodes.JsonArray();
        if (skill is not null)
        {
            var skillText = await File.ReadAllTextAsync(skill.FilePath, cancellationToken).ConfigureAwait(false);
            content.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["type"] = "text",
                ["text"] = $"请遵循以下技能说明（{skill.Name}）：\n{skillText}\n技能说明结束。"
            });
        }
        foreach (var attachment in attachments ?? [])
        {
            if (attachment.ImageMediaType is { } mediaType)
            {
                content.Add(new System.Text.Json.Nodes.JsonObject
                {
                    ["type"] = "image",
                    ["source"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["type"] = "base64",
                        ["media_type"] = mediaType,
                        ["data"] = Convert.ToBase64String(attachment.Image.Span)
                    }
                });
            }
            else if (!string.IsNullOrWhiteSpace(attachment.Text))
            {
                content.Add(new System.Text.Json.Nodes.JsonObject
                {
                    ["type"] = "text",
                    ["text"] = $"文本附件 {attachment.Name}：\n{attachment.Text}"
                });
            }
        }
        content.Add(new System.Text.Json.Nodes.JsonObject { ["type"] = "text", ["text"] = prompt });
        return content;
    }

    public async IAsyncEnumerable<AgentEvent> RunTurnAsync(
        AgentSession session,
        string prompt,
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        Func<AgentCommandApproval, CancellationToken, Task<bool>>? approveCommand = null,
        IReadOnlyList<AgentAttachment>? attachments = null,
        SkillInfo? skill = null,
        Func<AgentUserInputRequest, CancellationToken, Task<string?>>? requestUserInput = null)
    {
        if (!sessions.TryGetValue(session.ConversationId, out var runtimeSession)
            || session.CodexThreadId != $"direct:{session.ConversationId:N}")
            throw new InvalidOperationException("通用直连会话尚未初始化。");
        await runtimeSession.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        using var turn = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        runtimeSession.TurnCancellation = turn;
        runtimeSession.AllowCommandsWithoutPrompt = session.TurnOptions?.Approval == ApprovalPolicy.Never;
        runtimeSession.Sandbox = session.TurnOptions?.Sandbox ?? SandboxPolicy.WorkspaceWrite;
        try
        {
            await foreach (var item in RunDirectTurnAsync(runtimeSession, session, prompt, attachments, skill,
                approveCommand, turn.Token).ConfigureAwait(false))
                yield return item;
        }
        finally
        {
            runtimeSession.TurnCancellation = null;
            runtimeSession.Gate.Release();
        }
    }

    private async IAsyncEnumerable<AgentEvent> RunDirectTurnAsync(
        RuntimeSession runtimeSession,
        AgentSession session,
        string prompt,
        IReadOnlyList<AgentAttachment>? attachments,
        SkillInfo? skill,
        Func<AgentCommandApproval, CancellationToken, Task<bool>>? approveCommand,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var messages = await BuildDirectMessagesAsync(session, prompt, attachments, skill, cancellationToken).ConfigureAwait(false);
        var maxToolRounds = Math.Max(1, options.MaxToolRounds);
        for (var round = 0; round < maxToolRounds; round++)
        {
                JsonArray? assistantContent = null;
                IReadOnlyList<JsonElement> toolUses = [];
                await foreach (var part in ReadAnthropicStreamAsync(runtimeSession, session, messages, cancellationToken).ConfigureAwait(false))
                {
                    if (part.Error is { } error)
                    {
                        yield return new AgentEvent(AgentEventKind.Error, error, ErrorCode: part.ErrorCode ?? "claude.api_error", IsComplete: true);
                        yield break;
                    }
                    if (part.Text is { Length: > 0 } text)
                        yield return new AgentEvent(AgentEventKind.TextDelta, text);
                    if (part.Content is { } content)
                    {
                        assistantContent = content;
                        toolUses = part.ToolUses ?? [];
                    }
                }
                if (assistantContent is null)
                {
                    yield return new AgentEvent(AgentEventKind.Error, "通用直连 Anthropic 响应缺少 content。", ErrorCode: "claude.invalid_response", IsComplete: true);
                    yield break;
                }
                messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = assistantContent.DeepClone() });

                if (toolUses.Count == 0)
                {
                    yield return new AgentEvent(AgentEventKind.Completed, "执行完成", IsComplete: true);
                    yield break;
                }

                var toolResults = new JsonArray();
                foreach (var toolUse in toolUses)
                {
                    var toolId = GetJsonString(toolUse, "id") ?? Guid.NewGuid().ToString("N");
                    var toolName = GetJsonString(toolUse, "name") ?? "";
                    var input = toolUse.TryGetProperty("input", out var inputElement)
                        ? JsonNode.Parse(inputElement.GetRawText()) as JsonObject ?? []
                        : new JsonObject();
                    var kind = toolName.Equals("write_file", StringComparison.OrdinalIgnoreCase)
                        ? AgentEventKind.FileChange
                        : toolName.Equals("run_command", StringComparison.OrdinalIgnoreCase)
                            ? AgentEventKind.Command : AgentEventKind.Status;
                    yield return new AgentEvent(kind, $"通用直连 请求工具：{toolName}", "tool_use", toolUse.GetRawText());
                    var result = await ExecuteDirectToolAsync(runtimeSession, toolName, input, approveCommand,
                        cancellationToken).ConfigureAwait(false);
                    toolResults.Add(new JsonObject
                    {
                        ["type"] = "tool_result",
                        ["tool_use_id"] = toolId,
                        ["content"] = result.Content,
                        ["is_error"] = result.IsError
                    });
                    yield return new AgentEvent(kind, result.IsError ? $"工具失败：{toolName}" : $"工具完成：{toolName}",
                        "tool_result", result.Content);
                }
                messages.Add(new JsonObject { ["role"] = "user", ["content"] = toolResults });
        }
        yield return new AgentEvent(AgentEventKind.Error,
            $"通用直连 工具调用超过最大轮数（{maxToolRounds}）。请缩小任务范围后重试。",
            ErrorCode: "claude.tool_limit", IsComplete: true);
    }

    private async Task<JsonArray> BuildDirectMessagesAsync(
        AgentSession session,
        string prompt,
        IReadOnlyList<AgentAttachment>? attachments,
        SkillInfo? skill,
        CancellationToken cancellationToken)
    {
        var messages = new JsonArray();
        var history = await repository.ListMessagesAsync(session.ConversationId, cancellationToken).ConfigureAwait(false);
        foreach (var message in history)
        {
            if (message.Role is not (ConversationRole.User or ConversationRole.Assistant)
                || string.IsNullOrWhiteSpace(message.Content)) continue;
            messages.Add(new JsonObject
            {
                ["role"] = message.Role == ConversationRole.User ? "user" : "assistant",
                ["content"] = message.Content
            });
        }

        var currentContent = await BuildMessageContentAsync(prompt, attachments, skill, cancellationToken).ConfigureAwait(false);
        var lastUserIndex = -1;
        for (var index = messages.Count - 1; index >= 0; index--)
        {
            if (messages[index] is JsonObject item
                && string.Equals(item["role"]?.GetValue<string>(), "user", StringComparison.Ordinal))
            {
                lastUserIndex = index;
                break;
            }
        }
        var lastUserText = lastUserIndex >= 0 && messages[lastUserIndex] is JsonObject lastUser
            ? lastUser["content"]?.GetValue<string>()
            : null;
        var matchesCurrentPrompt = lastUserIndex >= 0 && (string.Equals(lastUserText, prompt, StringComparison.Ordinal)
            || (!string.IsNullOrWhiteSpace(lastUserText) && lastUserText.EndsWith(prompt, StringComparison.Ordinal)));
        if (matchesCurrentPrompt && messages[lastUserIndex] is JsonObject currentUser)
            currentUser["content"] = currentContent;
        else
            messages.Add(new JsonObject { ["role"] = "user", ["content"] = currentContent });
        return messages;
    }

    private async IAsyncEnumerable<DirectStreamPart> ReadAnthropicStreamAsync(RuntimeSession runtimeSession, AgentSession session,
        JsonArray messages, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var endpoint = runtimeSession.DirectBaseUrl!.TrimEnd('/');
        if (!endpoint.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) endpoint += "/v1";
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint + "/messages");
        request.Headers.TryAddWithoutValidation("x-api-key", runtimeSession.DirectApiKey);
        request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        var bodyOptions = new JsonObject
        {
            ["model"] = session.Model,
            ["max_tokens"] = 8192,
            ["tools"] = BuildDirectToolDefinitions(),
            ["messages"] = messages.DeepClone(),
            ["stream"] = true
        };
        var effort = session.TurnOptions?.Effort ?? ReasoningEffort.Default;
        ModelReasoning.Resolve(session.Model, session.ReasoningMode, effort).ApplyToMessages(bodyOptions);
        request.Content = JsonContent.Create(bodyOptions);
        using var response = await DirectHttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            yield return new DirectStreamPart(Error: $"通用直连 Anthropic Messages 返回 HTTP {(int)response.StatusCode}：{TrimDiagnostic(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false))}");
            yield break;
        }

        // Keep compatibility with gateways that ignore stream=true and return
        // one ordinary Messages JSON response.
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.TryGetProperty("type", out var responseType)
                && string.Equals(responseType.GetString(), "error", StringComparison.OrdinalIgnoreCase))
            {
                yield return new DirectStreamPart(Error: TrimDiagnostic(body));
                yield break;
            }
            if (!root.TryGetProperty("content", out var responseContent) || responseContent.ValueKind != JsonValueKind.Array)
            {
                yield return new DirectStreamPart(Error: "通用直连 Anthropic 响应缺少 content。", ErrorCode: "claude.invalid_response");
                yield break;
            }
            var fallbackContent = JsonNode.Parse(responseContent.GetRawText()) as JsonArray ?? [];
            foreach (var item in responseContent.EnumerateArray())
            {
                if (GetJsonString(item, "type") == "text" && GetJsonString(item, "text") is { Length: > 0 } text)
                    yield return new DirectStreamPart(Text: text);
            }
            var fallbackToolUses = fallbackContent.OfType<JsonObject>()
                .Where(x => x["type"]?.GetValue<string>() == "tool_use")
                .Select(x => JsonDocument.Parse(x.ToJsonString()).RootElement.Clone()).ToArray();
            yield return new DirectStreamPart(Content: fallbackContent, ToolUses: fallbackToolUses);
            yield break;
        }

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false));
        var content = new JsonArray();
        var toolInput = new Dictionary<int, StringBuilder>();
        var toolIds = new Dictionary<int, (string Id, string Name)>();
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
            var payload = line[5..].Trim();
            if (payload == "[DONE]") break;
            JsonDocument document;
            try { document = JsonDocument.Parse(payload); }
            catch (JsonException) { continue; }
            using (document)
            {
                var root = document.RootElement;
                var type = GetJsonString(root, "type");
                if (string.Equals(type, "error", StringComparison.OrdinalIgnoreCase))
                {
                    yield return new DirectStreamPart(Error: TrimDiagnostic(root.GetRawText()));
                    yield break;
                }
                if (string.Equals(type, "content_block_start", StringComparison.OrdinalIgnoreCase)
                    && root.TryGetProperty("index", out var startIndexElement)
                    && root.TryGetProperty("content_block", out var block))
                {
                    var index = startIndexElement.GetInt32();
                    var blockType = GetJsonString(block, "type");
                    if (blockType == "tool_use")
                    {
                        var id = GetJsonString(block, "id") ?? Guid.NewGuid().ToString("N");
                        var name = GetJsonString(block, "name") ?? "";
                        toolIds[index] = (id, name);
                        toolInput[index] = new StringBuilder();
                        content.Add(new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = name, ["input"] = new JsonObject() });
                    }
                    else content.Add(JsonNode.Parse(block.GetRawText()));
                    continue;
                }
                if (string.Equals(type, "content_block_delta", StringComparison.OrdinalIgnoreCase)
                    && root.TryGetProperty("index", out var deltaIndexElement)
                    && root.TryGetProperty("delta", out var delta))
                {
                    var index = deltaIndexElement.GetInt32();
                    var deltaType = GetJsonString(delta, "type");
                    if (deltaType == "text_delta")
                    {
                        var text = GetJsonString(delta, "text");
                        if (!string.IsNullOrEmpty(text))
                        {
                            if (index < content.Count && content[index] is JsonObject textBlock)
                                textBlock["text"] = (textBlock["text"]?.GetValue<string>() ?? "") + text;
                            yield return new DirectStreamPart(Text: text);
                        }
                    }
                    else if (deltaType is "thinking_delta" or "signature_delta" && index < content.Count && content[index] is JsonObject thinkingBlock)
                    {
                        var field = deltaType == "thinking_delta" ? "thinking" : "signature";
                        thinkingBlock[field] = (thinkingBlock[field]?.GetValue<string>() ?? "") + GetJsonString(delta, field);
                    }
                    else if (deltaType == "input_json_delta" && toolInput.TryGetValue(index, out var input))
                        input.Append(GetJsonString(delta, "partial_json"));
                }
            }
        }

        foreach (var pair in toolInput)
        {
            if (!toolIds.TryGetValue(pair.Key, out var tool)) continue;
            var block = pair.Key < content.Count ? content[pair.Key] as JsonObject : null;
            if (block is null) continue;
            try { block["input"] = JsonNode.Parse(pair.Value.ToString()) as JsonObject ?? []; }
            catch (JsonException) { block["input"] = new JsonObject(); }
        }
        var toolUses = content.OfType<JsonObject>()
            .Where(x => string.Equals(x["type"]?.GetValue<string>(), "tool_use", StringComparison.OrdinalIgnoreCase))
            .Select(x => JsonDocument.Parse(x.ToJsonString()).RootElement.Clone()).ToArray();
        yield return new DirectStreamPart(Content: content, ToolUses: toolUses);
    }

    private sealed record DirectStreamPart(string? Text = null, JsonArray? Content = null,
        IReadOnlyList<JsonElement>? ToolUses = null, string? Error = null, string? ErrorCode = null);

    private static JsonArray BuildDirectToolDefinitions() =>
    [
        new JsonObject
        {
            ["name"] = "list_files",
            ["description"] = "列出当前工作区目录中的文件和子目录。",
            ["input_schema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["path"] = new JsonObject { ["type"] = "string", ["description"] = "相对于工作区的目录，默认为当前目录。" } }
            }
        },
        new JsonObject
        {
            ["name"] = "read_file",
            ["description"] = "读取当前工作区中的文本文件。",
            ["input_schema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["path"] = new JsonObject { ["type"] = "string", ["description"] = "相对于工作区的文件路径。" } },
                ["required"] = new JsonArray("path")
            }
        },
        new JsonObject
        {
            ["name"] = "write_file",
            ["description"] = "写入当前工作区中的文本文件。写入操作需要用户审批。",
            ["input_schema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["path"] = new JsonObject { ["type"] = "string" },
                    ["content"] = new JsonObject { ["type"] = "string" }
                },
                ["required"] = new JsonArray("path", "content")
            }
        },
        new JsonObject
        {
            ["name"] = "run_command",
            ["description"] = "在当前工作区执行命令并返回标准输出和错误输出。命令执行需要用户审批。",
            ["input_schema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["command"] = new JsonObject { ["type"] = "string" },
                    ["cwd"] = new JsonObject { ["type"] = "string" }
                },
                ["required"] = new JsonArray("command")
            }
        }
    ];

    private async Task<DirectToolResult> ExecuteDirectToolAsync(
        RuntimeSession runtimeSession,
        string toolName,
        JsonObject input,
        Func<AgentCommandApproval, CancellationToken, Task<bool>>? approveCommand,
        CancellationToken cancellationToken)
    {
        try
        {
            var root = runtimeSession.WorkingDirectory ?? throw new InvalidOperationException("通用直连 工作目录未初始化。");
            switch (toolName)
            {
                case "list_files":
                {
                    var directory = ResolveDirectWorkspacePath(root, GetInputString(input, "path") ?? ".");
                    if (!Directory.Exists(directory)) return DirectToolResult.Error("目录不存在。");
                    var files = Directory.EnumerateFileSystemEntries(directory)
                        .Take(200)
                        .Select(path => new
                        {
                            path = Path.GetRelativePath(root, path),
                            type = Directory.Exists(path) ? "directory" : "file"
                        }).ToArray();
                    return DirectToolResult.Success(JsonSerializer.Serialize(files));
                }
                case "read_file":
                {
                    var path = ResolveDirectWorkspacePath(root, GetInputString(input, "path")
                        ?? throw new InvalidOperationException("read_file 缺少 path。"));
                    if (!File.Exists(path)) return DirectToolResult.Error("文件不存在。");
                    var info = new FileInfo(path);
                    if (info.Length > 512 * 1024) return DirectToolResult.Error("文件超过 512 KB，拒绝读取。");
                    return DirectToolResult.Success(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
                }
                case "write_file":
                {
                    if (runtimeSession.Sandbox == SandboxPolicy.ReadOnly)
                        return DirectToolResult.Error("当前沙箱为只读，拒绝写入文件。");
                    var relative = GetInputString(input, "path") ?? throw new InvalidOperationException("write_file 缺少 path。");
                    var content = GetInputString(input, "content") ?? throw new InvalidOperationException("write_file 缺少 content。");
                    if (content.Length > 2 * 1024 * 1024) return DirectToolResult.Error("写入内容超过 2 MB，拒绝写入。");
                    var path = ResolveDirectWorkspacePath(root, relative);
                    if (!await ConfirmDirectToolAsync(runtimeSession, approveCommand,
                        $"写入文件：{Path.GetRelativePath(root, path)}", cancellationToken).ConfigureAwait(false))
                        return DirectToolResult.Error("用户拒绝了文件写入。");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllTextAsync(path, content, cancellationToken).ConfigureAwait(false);
                    return DirectToolResult.Success($"已写入 {Path.GetRelativePath(root, path)}。");
                }
                case "run_command":
                {
                    if (runtimeSession.Sandbox == SandboxPolicy.ReadOnly)
                        return DirectToolResult.Error("当前沙箱为只读，拒绝执行命令。");
                    var command = GetInputString(input, "command") ?? throw new InvalidOperationException("run_command 缺少 command。");
                    if (command.Length > 10_000) return DirectToolResult.Error("命令超过 10000 个字符，拒绝执行。");
                    var cwd = ResolveDirectWorkspacePath(root, GetInputString(input, "cwd") ?? ".");
                    if (!Directory.Exists(cwd)) return DirectToolResult.Error("命令工作目录不存在。");
                    if (!await ConfirmDirectToolAsync(runtimeSession, approveCommand,
                        $"执行命令：{command}", cancellationToken).ConfigureAwait(false))
                        return DirectToolResult.Error("用户拒绝了命令执行。");
                    var start = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
                        WorkingDirectory = cwd,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    if (OperatingSystem.IsWindows())
                    {
                        start.ArgumentList.Add("/d");
                        start.ArgumentList.Add("/s");
                        start.ArgumentList.Add("/c");
                        start.ArgumentList.Add(command);
                    }
                    else
                    {
                        start.ArgumentList.Add("-lc");
                        start.ArgumentList.Add(command);
                    }
                    using var process = new System.Diagnostics.Process { StartInfo = start };
                    if (!process.Start()) return DirectToolResult.Error("无法启动命令进程。");
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromMinutes(2));
                    var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                    var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                    await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                    var output = $"退出码：{process.ExitCode}\n标准输出：\n{TrimDiagnostic(await stdout.ConfigureAwait(false))}\n标准错误：\n{TrimDiagnostic(await stderr.ConfigureAwait(false))}";
                    return process.ExitCode == 0 ? DirectToolResult.Success(output) : DirectToolResult.Error(output);
                }
                default:
                    return DirectToolResult.Error($"未支持的 通用直连 工具：{toolName}");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception) { return DirectToolResult.Error(exception.Message); }
    }

    private static async Task<bool> ConfirmDirectToolAsync(RuntimeSession runtimeSession,
        Func<AgentCommandApproval, CancellationToken, Task<bool>>? approveCommand,
        string operation, CancellationToken cancellationToken)
    {
        if (runtimeSession.AllowCommandsWithoutPrompt) return true;
        if (approveCommand is null) return false;
        return await approveCommand(new AgentCommandApproval(operation,
            runtimeSession.WorkingDirectory ?? "", "通用直连工具请求"), cancellationToken).ConfigureAwait(false);
    }

    private static string ResolveDirectWorkspacePath(string root, string path)
    {
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var fullPath = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(fullRoot, path));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var prefix = Path.EndsInDirectorySeparator(fullRoot) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
        if (!string.Equals(fullPath, fullRoot, comparison)
            && !fullPath.StartsWith(prefix, comparison))
            throw new InvalidOperationException("工具路径必须位于当前工作区内。");
        return fullPath;
    }

    private static string? GetInputString(JsonObject input, string name) =>
        input[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string? GetJsonString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private sealed record DirectToolResult(string Content, bool IsError)
    {
        public static DirectToolResult Success(string content) => new(content, false);
        public static DirectToolResult Error(string content) => new(content, true);
    }

    private static string TrimDiagnostic(string value)
    {
        var compact = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return compact.Length <= 500 ? compact : compact[..500] + "…";
    }

    public Task InterruptAsync(AgentSession session, CancellationToken cancellationToken = default)
    {
        if (sessions.TryGetValue(session.ConversationId, out var runtimeSession))
            runtimeSession.CancelTurn();
        return Task.CompletedTask;
    }

    public async Task<RuntimeStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await ResolveConnectionAsync(cancellationToken).ConfigureAwait(false);
            var running = sessions.Values.Any(x => x.TurnCancellation is not null);
            return new(true, running, "Messages", null, running ? "通用直连正在执行" : "通用直连已配置");
        }
        catch (InvalidOperationException ex) { return new(false, false, "Messages", null, ex.Message); }
    }

    public Task<string> TestMcpAsync(McpServerRecord server, CancellationToken cancellationToken = default) =>
        Task.FromException<string>(new NotSupportedException("通用直连尚不支持 MCP 测试。"));

    public Task<NativeCommandResult> CompactAsync(AgentSession session, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "通用直连尚不支持 compact 命令。"));

    public Task<NativeCommandResult> GetGoalAsync(AgentSession session, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "通用直连尚不支持 Goal 命令。"));

    public Task<NativeCommandResult> SetGoalAsync(AgentSession session, string objective, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "通用直连尚不支持 Goal 命令。"));

    public Task<NativeCommandResult> SetGoalStatusAsync(AgentSession session, bool paused, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "通用直连尚不支持 Goal 命令。"));

    public Task<NativeCommandResult> ClearGoalAsync(AgentSession session, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "通用直连尚不支持 Goal 命令。"));

    public Task<NativeCommandResult> ReloadMcpAsync(AgentSession session, CancellationToken cancellationToken = default) =>
        Task.FromResult(new NativeCommandResult(false, "通用直连尚不支持重新加载 MCP。"));

    public ValueTask DisposeAsync()
    {
        foreach (var session in sessions.Values) session.CancelTurn();
        sessions.Clear();
        return ValueTask.CompletedTask;
    }

    private sealed class RuntimeSession
    {
        public string? DirectBaseUrl;
        public string? DirectApiKey;
        public string? WorkingDirectory;
        public SandboxPolicy Sandbox;
        public bool AllowCommandsWithoutPrompt;
        public volatile CancellationTokenSource? TurnCancellation;
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public void CancelTurn()
        {
            try { TurnCancellation?.Cancel(); }
            catch (ObjectDisposedException) { /* The turn finished before cancellation. */ }
        }
    }
}

public sealed class MessagesRuntimeOptions
{
    public int MaxToolRounds { get; set; } = 64;
}
