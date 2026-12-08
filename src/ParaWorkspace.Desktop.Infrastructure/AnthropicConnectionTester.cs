using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Infrastructure;

public sealed class AnthropicConnectionTester(IHttpClientFactory clients) : IAnthropicConnectionTester
{
    public async Task<(bool Success, string Message)> TestModelAsync(
        string baseUrl, string model, string? apiKey, CancellationToken cancellationToken = default, ReasoningMode mode = ReasoningMode.Auto)
    {
        if (!ProviderEndpoints.IsValid(baseUrl) || string.IsNullOrWhiteSpace(model))
            return (false, "请填写有效的接入点并选择模型。");
        if (string.IsNullOrWhiteSpace(apiKey))
            return (false, "当前接入点没有可用的安全凭据。");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            var endpoint = baseUrl.Trim().TrimEnd('/');
            if (!endpoint.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) endpoint += "/v1";
            endpoint += "/messages";
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.TryAddWithoutValidation("x-api-key", apiKey.Trim());
            request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            var bodyOptions = new JsonObject
            {
                ["model"] = model, ["max_tokens"] = 32,
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "Reply OK." })
            };
            ModelReasoning.Resolve(model, mode, ReasoningEffort.Default).ApplyToMessages(bodyOptions);
            request.Content = JsonContent.Create(bodyOptions);
            using var client = clients.CreateClient("provider-test");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
                return (false, $"Anthropic Messages 返回 HTTP {(int)response.StatusCode}：{Trim(body)}");
            try
            {
                using var json = JsonDocument.Parse(body);
                string? text = null;
                if (json.RootElement.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                {
                    foreach (var block in content.EnumerateArray())
                    {
                        if (block.TryGetProperty("text", out var textValue) && textValue.ValueKind == JsonValueKind.String)
                        {
                            text = textValue.GetString();
                            break;
                        }
                    }
                }
                return (true, string.IsNullOrWhiteSpace(text) ? "Anthropic Messages 已返回成功响应。" : $"Anthropic Messages 已返回：{text}");
            }
            catch (JsonException) { return (true, "Anthropic Messages 已返回成功响应。" ); }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (false, "Anthropic Messages 请求超时。");
        }
        catch (HttpRequestException) { return (false, "无法连接 Anthropic Messages 接入点。"); }
        catch (JsonException) { return (false, "Anthropic Messages 返回内容无法解析。"); }
    }

    private static string Trim(string value)
    {
        var compact = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return compact.Length <= 500 ? compact : compact[..500] + "…";
    }
}
