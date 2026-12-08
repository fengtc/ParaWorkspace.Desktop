using System.Text.Json.Nodes;

namespace ParaWorkspace.Desktop.Core;

public enum ReasoningMode { Auto, ServiceDefault, NamedLevels, LevelsWithoutMedium, TokenBudget }

public sealed record ModelReasoning(string? ResponsesEffort, string? AnthropicEffort, int? ThinkingBudget)
{
    public static ReasoningMode ResolveMode(string? model, ReasoningMode mode)
    {
        if (mode != ReasoningMode.Auto) return mode;
        var id = model?.Split('/').Last().Trim() ?? "";
        if (id.Equals("deepseek-v4.1", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("deepseek-v4.1-", StringComparison.OrdinalIgnoreCase))
            return ReasoningMode.LevelsWithoutMedium;
        if (id.Equals("glm-5.4-inner", StringComparison.OrdinalIgnoreCase))
            return ReasoningMode.TokenBudget;
        return ReasoningMode.ServiceDefault;
    }

    public static ModelReasoning Resolve(string? model, ReasoningMode mode, ReasoningEffort requested)
    {
        mode = ResolveMode(model, mode);
        if (mode == ReasoningMode.ServiceDefault)
            return new(null, null, null);

        var effort = requested;
        if (mode == ReasoningMode.LevelsWithoutMedium && effort is ReasoningEffort.Default or ReasoningEffort.Medium)
            effort = ReasoningEffort.High;
        var level = effort switch
        {
            ReasoningEffort.Low => "low",
            ReasoningEffort.High => "high",
            ReasoningEffort.ExtraHigh => "xhigh",
            _ => "medium"
        };
        if (mode is ReasoningMode.NamedLevels or ReasoningMode.LevelsWithoutMedium)
            return new(level, level == "xhigh" ? "max" : level, null);

        int? budget = effort switch
        {
            ReasoningEffort.Low => 1024,
            ReasoningEffort.Medium => 2048,
            ReasoningEffort.High => 4096,
            ReasoningEffort.ExtraHigh => 6144,
            _ => null
        };
        return new(level, null, budget);
    }

    public void ApplyToMessages(JsonObject body)
    {
        if (AnthropicEffort is not null)
            body["output_config"] = new JsonObject { ["effort"] = AnthropicEffort };
        if (ThinkingBudget is { } budget)
            body["thinking"] = new JsonObject { ["type"] = "enabled", ["budget_tokens"] = budget };
    }
}
