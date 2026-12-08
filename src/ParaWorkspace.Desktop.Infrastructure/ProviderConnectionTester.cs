using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Infrastructure;

public sealed class ProviderConnectionTester(IHttpClientFactory clients) : IProviderConnectionTester
{
    public async Task<(bool Success, string Message)> TestModelAsync(string baseUrl, string model, string? apiKey, CancellationToken ct = default, ReasoningMode mode = ReasoningMode.Auto)
    {
        if (!ProviderEndpoints.IsValid(baseUrl) || string.IsNullOrWhiteSpace(model))
            return (false, "请填写有效的接入点并选择模型。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl.Trim().TrimEnd('/') + "/responses");
            var body = new JsonObject
            {
                ["model"] = model, ["input"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "Reply OK." }), ["stream"] = true, ["store"] = false
            };
            if (ModelReasoning.Resolve(model, mode, ReasoningEffort.Default).ResponsesEffort is { } effort)
                body["reasoning"] = new JsonObject { ["effort"] = effort };
            request.Content = JsonContent.Create(body);
            if (!string.IsNullOrWhiteSpace(apiKey)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            using var client = clients.CreateClient("provider-test");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var suffix = "";
                if (response.Headers.TryGetValues("x-request-id", out var values) && values.FirstOrDefault() is { Length: <= 100 } id
                    && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) suffix = $"，请求 ID {id}";
                return (false, $"模型 {model} 的 Responses 请求返回 HTTP {(int)response.StatusCode}{suffix}。");
            }
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));
            while (await reader.ReadLineAsync(timeout.Token) is { } line)
            {
                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                var data = line[5..].Trim();
                if (data == "[DONE]") break;
                using var json = JsonDocument.Parse(data);
                if (!json.RootElement.TryGetProperty("type", out var type)) continue;
                if (type.GetString() == "response.completed") return (true, $"模型 {model} 已完成 Responses 测试。");
                if (type.GetString() is "error" or "response.failed" or "response.incomplete") break;
            }
            return (false, "模型接口已响应，但未返回完成事件。");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return (false, "模型响应超时。"); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or FormatException)
        { return (false, "无法取得有效的模型响应。"); }
    }

    public async Task<ProviderModelsResult> ListModelsAsync(string baseUrl, string? apiKey, CancellationToken cancellationToken = default)
    {
        if (!ProviderEndpoints.IsValid(baseUrl))
            return new(null, "请输入有效的 HTTP(S) 接入点。");

        try
        {
            var endpoint = new Uri(baseUrl.Trim().TrimEnd('/') + "/models");
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            if (!string.IsNullOrWhiteSpace(apiKey))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());

            using var client = clients.CreateClient("provider-test");
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return new(null, $"读取模型失败（HTTP {(int)response.StatusCode}）。可手工填写模型 ID。");

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return new(null, "接入点未返回兼容的模型列表。");

            var models = data.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var id)
                    && id.ValueKind == JsonValueKind.String)
                .Select(item => item.GetProperty("id").GetString()!.Trim())
                .Where(id => id.Length is > 0 and <= 256 && !id.Any(char.IsControl))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return new(models, models.Length == 0 ? "接入点未返回模型。可手工填写模型 ID。" : $"已读取 {models.Length} 个模型。");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(null, "读取模型超时。");
        }
        catch (JsonException) { return new(null, "接入点返回的模型列表无法解析。"); }
        catch (HttpRequestException) { return new(null, "无法连接接入点。"); }
        catch (FormatException) { return new(null, "接入点或 API Key 格式无效。"); }
    }
}
