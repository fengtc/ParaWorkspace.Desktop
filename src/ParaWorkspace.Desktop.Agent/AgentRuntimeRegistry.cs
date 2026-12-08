using System.Collections.Concurrent;
using ParaWorkspace.Desktop.Core;

namespace ParaWorkspace.Desktop.Agent;

/// <summary>
/// 按引擎身份管理运行时实例，避免 UI 通过单例属性隐式选择 Codex。
/// </summary>
public sealed class AgentRuntimeRegistry : IAsyncDisposable
{
    private readonly ConcurrentDictionary<AgentKind, IAgentRuntime> runtimes = new();

    public IReadOnlyCollection<AgentKind> RegisteredKinds => runtimes.Keys.ToArray();

    public void Register(AgentKind kind, IAgentRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        if (!runtimes.TryAdd(kind, runtime))
            throw new InvalidOperationException($"引擎 {kind} 已注册运行时。");
    }

    public bool TryGet(AgentKind kind, out IAgentRuntime? runtime) => runtimes.TryGetValue(kind, out runtime);

    public IAgentRuntime GetRequired(AgentKind kind) =>
        runtimes.TryGetValue(kind, out var runtime)
            ? runtime
            : throw new InvalidOperationException($"引擎 {kind} 尚未配置或未安装运行时。");

    public bool Remove(AgentKind kind, out IAgentRuntime? runtime) => runtimes.TryRemove(kind, out runtime);

    public async ValueTask DisposeAsync()
    {
        foreach (var runtime in runtimes.Values.Distinct())
            await runtime.DisposeAsync();
        runtimes.Clear();
    }
}

