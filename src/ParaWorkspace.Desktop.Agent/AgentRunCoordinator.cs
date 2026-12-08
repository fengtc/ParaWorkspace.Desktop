using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using ParaWorkspace.Desktop.Core;
using ParaWorkspace.Desktop.Infrastructure;

namespace ParaWorkspace.Desktop.Agent;

public sealed class AgentDispatch
{
    internal AgentDispatch(Guid dispatchId, Guid comparisonGroupId, IReadOnlyList<AgentRunHandle> runs)
    {
        DispatchId = dispatchId;
        ComparisonGroupId = comparisonGroupId;
        Runs = runs.ToArray();
    }

    public Guid DispatchId { get; }
    public Guid ComparisonGroupId { get; }
    public IReadOnlyList<AgentRunHandle> Runs { get; }
}

/// <summary>
/// 管理跨引擎 Run 的生命周期、并发上限和工作目录写入租约。
/// </summary>
public sealed class AgentRunCoordinator : IAsyncDisposable
{
    private readonly AgentRuntimeRegistry registry;
    private readonly IAgentPersistenceStore? persistence;
    private readonly string leaseOwnerId = $"desktop-{Environment.ProcessId}-{Guid.NewGuid():N}";
    private readonly SemaphoreSlim concurrency;
    private readonly DirectoryLeaseManager directoryLeases = new();
    private readonly ConcurrentDictionary<Guid, AgentRunHandle> runs = new();
    private readonly ConcurrentDictionary<Guid, AgentRunHandle> completedRuns = new();
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, byte>> groups = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> conversationGates = new();
    private readonly ConcurrentDictionary<Guid, AgentStartupBarrier> startupBarriers = new();

    public AgentRunCoordinator(AgentRuntimeRegistry registry, IAgentPersistenceStore? persistence = null, int maxConcurrency = 3)
    {
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
        this.persistence = persistence;
        if (maxConcurrency < 1) throw new ArgumentOutOfRangeException(nameof(maxConcurrency));
        concurrency = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    public IReadOnlyList<AgentRunSnapshot> Snapshot() =>
        runs.Values.Concat(completedRuns.Values).Select(x => x.Snapshot).OrderBy(x => x.CreatedAt).ToArray();

    public bool TryGetRun(Guid runId, out AgentRunHandle? handle) =>
        runs.TryGetValue(runId, out handle) || completedRuns.TryGetValue(runId, out handle);

    public AgentDispatch Dispatch(AgentDispatchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Participants is null || request.Participants.Count == 0)
            throw new ArgumentException("至少需要一个参与者。", nameof(request));

        var participants = request.Participants.ToArray();
        foreach (var participant in participants)
        {
            if (participant.ConversationId != participant.Conversation.Id)
                throw new ArgumentException("参与者 ConversationId 必须与 Conversation.Id 一致。", nameof(request));
            if (string.IsNullOrWhiteSpace(participant.WorkingDirectory))
                throw new ArgumentException("参与者工作目录不能为空。", nameof(request));
        }

        var dispatchId = request.EffectiveDispatchId;
        var comparisonGroupId = request.EffectiveComparisonGroupId;
        var group = groups.GetOrAdd(comparisonGroupId, _ => new ConcurrentDictionary<Guid, byte>());
        if (!HasOverlappingDirectories(participants))
            startupBarriers[comparisonGroupId] = new AgentStartupBarrier(participants.Length);
        var handles = new List<AgentRunHandle>(participants.Length);
        foreach (var participant in participants)
        {
            var handle = new AgentRunHandle(dispatchId, comparisonGroupId, participant, persistence);
            if (!runs.TryAdd(handle.RunId, handle))
                throw new InvalidOperationException($"运行 ID 冲突：{handle.RunId:N}");
            group.TryAdd(handle.RunId, 0);
            handles.Add(handle);
            // Dispatch is called from the Blazor UI event loop. Run the native
            // engine outside that context so a slow SDK startup or callback
            // cannot block approval buttons and other UI events.
            handle.Start(Task.Run(() => ExecuteAsync(handle)));
        }

        return new AgentDispatch(dispatchId, comparisonGroupId, handles);
    }

    public async Task StopAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        if (!runs.TryGetValue(runId, out var handle)) return;
        handle.MarkStopping();
        try
        {
            await handle.InterruptRuntimeAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            handle.SetError($"停止请求未确认：{exception.Message}");
            handle.MarkStopUnconfirmed();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            handle.SetError("停止请求被调用方取消，底层运行状态未确认。");
            handle.MarkStopUnconfirmed();
        }
        handle.Cancel();
        await handle.Completion.WaitAsync(cancellationToken);
    }

    public async Task StopGroupAsync(Guid comparisonGroupId, CancellationToken cancellationToken = default)
    {
        if (!groups.TryGetValue(comparisonGroupId, out var group)) return;
        var stops = group.Keys.Select(runId => StopAsync(runId, cancellationToken));
        await Task.WhenAll(stops);
    }

    public async Task AwaitDispatchAsync(AgentDispatch dispatch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        await Task.WhenAll(dispatch.Runs.Select(x => x.Completion.WaitAsync(cancellationToken)));
    }

    private async Task ExecuteAsync(AgentRunHandle handle)
    {
        var participant = handle.Participant;
        startupBarriers.TryGetValue(handle.ComparisonGroupId, out var startupBarrier);
        IDisposable? directoryLease = null;
        var persistentLeaseAcquired = false;
        SemaphoreSlim? conversationGate = null;
        var semaphoreHeld = false;
        try
        {
            handle.SetState(AgentRunState.Queued);
            await concurrency.WaitAsync(handle.StopToken);
            semaphoreHeld = true;

            conversationGate = conversationGates.GetOrAdd(participant.ConversationId, _ => new SemaphoreSlim(1, 1));
            await conversationGate.WaitAsync(handle.StopToken);
            directoryLease = await directoryLeases.AcquireAsync(participant.WorkingDirectory, handle.StopToken);
            if (persistence is not null)
            {
                while (!await persistence.TryAcquireWorkspaceLeaseAsync(
                    participant.WorkingDirectory, leaseOwnerId, handle.RunId.ToString("N"),
                    TimeSpan.FromMinutes(30), handle.StopToken))
                    await Task.Delay(TimeSpan.FromMilliseconds(250), handle.StopToken);
                persistentLeaseAcquired = true;
            }

            startupBarrier?.Arrive();
            await (startupBarrier?.WaitAsync(handle.StopToken) ?? Task.CompletedTask);
            handle.SetState(AgentRunState.Starting);
            var runtime = registry.GetRequired(participant.AgentKind);
            var session = await runtime.EnsureSessionAsync(participant.Conversation, participant.WorkingDirectory,
                handle.StopToken, participant.TurnOptions);
            handle.SetRuntimeSession(runtime, session);
            handle.SetNativeSession(session.CodexThreadId);
            handle.SetState(AgentRunState.Running);

            async Task<bool> ApproveAsync(AgentCommandApproval approval, CancellationToken ct)
            {
                handle.SetState(AgentRunState.WaitingForApproval);
                handle.Publish(new AgentEvent(AgentEventKind.Approval, approval.Command, Details: approval.Reason));
                try
                {
                    return participant.ApproveCommand is not null
                        && await participant.ApproveCommand(approval, ct);
                }
                finally
                {
                    if (!handle.StopToken.IsCancellationRequested) handle.SetState(AgentRunState.Running);
                }
            }

            async Task<string?> RequestUserInputAsync(AgentUserInputRequest request, CancellationToken ct)
            {
                handle.SetState(AgentRunState.WaitingForUserInput);
                try
                {
                    return participant.RequestUserInput is null
                        ? null
                        : await participant.RequestUserInput(request with
                        {
                            DispatchId = handle.DispatchId,
                            RunId = handle.RunId,
                            ConversationId = participant.ConversationId,
                            AgentKind = participant.AgentKind
                        }, ct);
                }
                finally
                {
                    if (!handle.StopToken.IsCancellationRequested) handle.SetState(AgentRunState.Running);
                }
            }

            await foreach (var agentEvent in runtime.RunTurnAsync(session, participant.Prompt, handle.StopToken,
                ApproveAsync, participant.Attachments, participant.Skill, RequestUserInputAsync).WithCancellation(handle.StopToken))
            {
                handle.Publish(agentEvent);
                if (agentEvent.Kind == AgentEventKind.Error)
                    handle.SetError(agentEvent.Text ?? "引擎执行失败");
            }

            if (handle.StopToken.IsCancellationRequested)
                handle.SetState(AgentRunState.Cancelled);
            else if (handle.Error is not null)
                handle.SetState(AgentRunState.Failed);
            else
                handle.SetState(AgentRunState.Succeeded);
        }
        catch (OperationCanceledException) when (handle.StopToken.IsCancellationRequested)
        {
            startupBarrier?.ReleaseAfterFailure();
            handle.SetState(handle.StopWasUnconfirmed ? AgentRunState.StopUnconfirmed : handle.StopRequested ? AgentRunState.Cancelled : AgentRunState.Failed);
        }
        catch (Exception exception)
        {
            startupBarrier?.ReleaseAfterFailure();
            handle.SetError(exception.Message);
            handle.SetState(AgentRunState.Failed);
        }
        finally
        {
            startupBarrier?.ReleaseAfterFailure();
            if (persistentLeaseAcquired && persistence is not null)
            {
                try
                {
                    await persistence.ReleaseWorkspaceLeaseAsync(
                        participant.WorkingDirectory, leaseOwnerId, handle.RunId.ToString("N"));
                }
                catch { }
            }
            directoryLease?.Dispose();
            if (conversationGate is not null)
                conversationGate.Release();
            if (semaphoreHeld) concurrency.Release();
            await handle.CompleteAsync();
            if (groups.TryGetValue(handle.ComparisonGroupId, out var group))
            {
                group.TryRemove(handle.RunId, out _);
                if (group.IsEmpty)
                {
                    groups.TryRemove(handle.ComparisonGroupId, out _);
                    startupBarriers.TryRemove(handle.ComparisonGroupId, out _);
                }
            }
            if (runs.TryRemove(handle.RunId, out _))
            {
                completedRuns[handle.RunId] = handle;
                TrimCompletedRuns();
            }
        }
    }

    private void TrimCompletedRuns()
    {
        const int retentionLimit = 256;
        var excess = completedRuns.Count - retentionLimit;
        if (excess <= 0) return;
        foreach (var handle in completedRuns.Values.OrderBy(x => x.CreatedAt).Take(excess))
            completedRuns.TryRemove(handle.RunId, out _);
    }

    private static bool HasOverlappingDirectories(IReadOnlyList<AgentParticipantRequest> participants)
    {
        for (var left = 0; left < participants.Count; left++)
        {
            var leftPath = Path.GetFullPath(participants[left].WorkingDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            for (var right = left + 1; right < participants.Count; right++)
            {
                var rightPath = Path.GetFullPath(participants[right].WorkingDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (leftPath.Equals(rightPath, comparison)
                    || leftPath.StartsWith(rightPath + Path.DirectorySeparatorChar, comparison)
                    || rightPath.StartsWith(leftPath + Path.DirectorySeparatorChar, comparison))
                    return true;
            }
        }
        return false;
    }

    public async ValueTask DisposeAsync()
    {
        var active = runs.Values.ToArray();
        try { await Task.WhenAll(active.Select(x => StopAsync(x.RunId))); }
        catch { }
        concurrency.Dispose();
        await directoryLeases.DisposeAsync();
        foreach (var gate in conversationGates.Values) gate.Dispose();
    }
}

public sealed class AgentRunHandle
{
    private readonly Channel<AgentRunEvent> channel = Channel.CreateUnbounded<AgentRunEvent>(new UnboundedChannelOptions
    {
        SingleReader = false,
        SingleWriter = false,
        AllowSynchronousContinuations = false
    });
    private readonly CancellationTokenSource stopCancellation = new();
    private readonly object stateLock = new();
    private Task? execution;
    private AgentRunState state = AgentRunState.Queued;
    private DateTimeOffset updatedAt = DateTimeOffset.UtcNow;
    private string? error;
    private string? nativeSessionId;
    private readonly System.Text.StringBuilder output = new();
    private readonly IAgentPersistenceStore? persistence;
    private readonly ConcurrentQueue<Task> persistenceWrites = new();
    private int eventSequence;
    private IAgentRuntime? runtime;
    private AgentSession? session;
    private bool stopWasUnconfirmed;

    internal AgentRunHandle(Guid dispatchId, Guid comparisonGroupId, AgentParticipantRequest participant, IAgentPersistenceStore? persistence)
    {
        DispatchId = dispatchId;
        ComparisonGroupId = comparisonGroupId;
        Participant = participant;
        RunId = Guid.NewGuid();
        CreatedAt = DateTimeOffset.UtcNow;
        this.persistence = persistence;
    }

    public Guid DispatchId { get; }
    public Guid ComparisonGroupId { get; }
    public Guid RunId { get; }
    public AgentParticipantRequest Participant { get; }
    public DateTimeOffset CreatedAt { get; }
    public bool StopRequested => stopCancellation.IsCancellationRequested;
    public bool StopWasUnconfirmed { get { lock (stateLock) return stopWasUnconfirmed; } }
    public CancellationToken StopToken => stopCancellation.Token;
    public Task Completion => execution ?? Task.CompletedTask;
    public string? Error { get { lock (stateLock) return error; } }
    public AgentRunSnapshot Snapshot
    {
        get
        {
            lock (stateLock)
                return new(DispatchId, ComparisonGroupId, RunId, Participant.ConversationId, Participant.AgentKind,
                    state, Participant.WorkingDirectory, Participant.Conversation.Model, CreatedAt, updatedAt,
                    error, nativeSessionId, output.ToString());
        }
    }

    public async IAsyncEnumerable<AgentRunEvent> ReadEventsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken))
            yield return item;
    }

    internal void Start(Task task) => execution = task;

    internal void SetRuntimeSession(IAgentRuntime runtime, AgentSession session)
    {
        lock (stateLock)
        {
            this.runtime = runtime;
            this.session = session;
        }
    }

    internal void SetState(AgentRunState next)
    {
        lock (stateLock)
        {
            state = next;
            updatedAt = DateTimeOffset.UtcNow;
        }
        Publish(null);
        PersistSnapshot();
    }

    internal void SetError(string value)
    {
        lock (stateLock)
        {
            error = value;
            updatedAt = DateTimeOffset.UtcNow;
        }
        PersistSnapshot();
    }

    internal void MarkStopUnconfirmed()
    {
        lock (stateLock)
        {
            stopWasUnconfirmed = true;
            state = AgentRunState.StopUnconfirmed;
            updatedAt = DateTimeOffset.UtcNow;
        }
        Publish(null);
    }

    internal void SetNativeSession(string value)
    {
        lock (stateLock) nativeSessionId = value;
        PersistSnapshot();
    }

    internal void Publish(AgentEvent? agentEvent)
    {
        AgentRunSnapshot snapshot = Snapshot;
        if (agentEvent?.Text is { Length: > 0 } text && agentEvent.Kind == AgentEventKind.TextDelta)
        {
            lock (stateLock) output.Append(text);
            snapshot = Snapshot;
        }
        channel.Writer.TryWrite(new(DispatchId, ComparisonGroupId, RunId, Participant.ConversationId,
            Participant.AgentKind, snapshot.State, agentEvent, DateTimeOffset.UtcNow, snapshot.Error));
        if (persistence is not null)
        {
            var sequence = Interlocked.Increment(ref eventSequence);
            TrackPersistence(persistence.AppendEventAsync(new AgentEventEntity
            {
                Id = Guid.NewGuid(),
                RunId = RunId,
                ConversationId = Participant.ConversationId,
                Sequence = sequence,
                Kind = agentEvent?.Kind.ToString() ?? "status",
                Text = agentEvent?.Text,
                PayloadJson = agentEvent is null ? "{}" : JsonSerializer.Serialize(agentEvent),
                CreatedAt = DateTimeOffset.UtcNow
            }));
            PersistSnapshot(snapshot);
        }
    }

    internal void MarkStopping()
    {
        if (!stopCancellation.IsCancellationRequested) SetState(AgentRunState.Stopping);
    }

    internal void Cancel()
    {
        if (!stopCancellation.IsCancellationRequested) stopCancellation.Cancel();
    }

    internal async Task InterruptRuntimeAsync(CancellationToken cancellationToken)
    {
        IAgentRuntime? currentRuntime;
        AgentSession? currentSession;
        lock (stateLock)
        {
            currentRuntime = runtime;
            currentSession = session;
        }
        if (currentRuntime is not null && currentSession is not null)
            await currentRuntime.InterruptAsync(currentSession, cancellationToken);
    }

    internal async Task CompleteAsync()
    {
        channel.Writer.TryComplete();
        PersistSnapshot(Snapshot with { UpdatedAt = DateTimeOffset.UtcNow });
        var writes = persistenceWrites.ToArray();
        if (writes.Length == 0) return;
        try { await Task.WhenAll(writes).ConfigureAwait(false); }
        catch { }
    }

    private void PersistSnapshot(AgentRunSnapshot? snapshot = null)
    {
        if (persistence is null) return;
        var value = snapshot ?? Snapshot;
        var status = value.State switch
        {
            AgentRunState.WaitingForApproval => "waiting_approval",
            AgentRunState.WaitingForUserInput => "waiting_user_input",
            _ => value.State.ToString().ToLowerInvariant()
        };
        TrackPersistence(persistence.SaveRunAsync(new AgentRunEntity
        {
            Id = RunId,
            ConversationId = value.ConversationId,
            ComparisonGroupId = ComparisonGroupId,
            DispatchId = DispatchId.ToString("N"),
            AgentKind = value.AgentKind.ToString().ToLowerInvariant(),
            NativeSessionId = value.NativeSessionId,
            WorkingDirectory = value.WorkingDirectory,
            Status = status,
            SnapshotJson = JsonSerializer.Serialize(value),
            PartialOutput = value.Output ?? "",
            Error = value.Error,
            CreatedAt = value.CreatedAt,
            CompletedAt = value.State is AgentRunState.Succeeded or AgentRunState.Failed or AgentRunState.Cancelled or AgentRunState.StopUnconfirmed
                ? value.UpdatedAt : null
        }));
    }

    private void TrackPersistence(Task task) => persistenceWrites.Enqueue(task);
}

internal sealed class AgentStartupBarrier(int participantCount)
{
    private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int remaining = participantCount;

    public void Arrive()
    {
        if (Interlocked.Decrement(ref remaining) <= 0)
            released.TrySetResult();
    }

    public Task WaitAsync(CancellationToken cancellationToken) => released.Task.WaitAsync(cancellationToken);

    public void ReleaseAfterFailure() => released.TrySetResult();
}

internal sealed class DirectoryLeaseManager : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly List<Lease> active = [];

    public async Task<IDisposable> AcquireAsync(string path, CancellationToken cancellationToken)
    {
        var normalized = Normalize(path);
        while (true)
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                var conflicting = active.FirstOrDefault(x => PathsOverlap(x.Path, normalized));
                if (conflicting is null)
                {
                    var lease = new Lease(this, normalized);
                    active.Add(lease);
                    return lease;
                }
                var wait = conflicting.Released.Task;
                _ = wait;
            }
            finally { gate.Release(); }

            await WaitForReleaseAsync(normalized, cancellationToken);
        }
    }

    private async Task WaitForReleaseAsync(string path, CancellationToken cancellationToken)
    {
        Task[] waits;
        await gate.WaitAsync(cancellationToken);
        try { waits = active.Where(x => PathsOverlap(x.Path, path)).Select(x => x.Released.Task).ToArray(); }
        finally { gate.Release(); }
        if (waits.Length > 0) await Task.WhenAny(waits).WaitAsync(cancellationToken);
    }

    private void Release(Lease lease)
    {
        gate.Wait();
        try
        {
            active.Remove(lease);
            lease.Released.TrySetResult();
        }
        finally { gate.Release(); }
    }

    private static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("工作目录不能为空。", nameof(path));
        var full = Path.GetFullPath(path.Trim());
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException($"工作目录不存在：{full}");
        try
        {
            var resolved = new DirectoryInfo(full).ResolveLinkTarget(true);
            if (resolved is not null) full = resolved.FullName;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static bool PathsOverlap(string left, string right)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return left.Equals(right, comparison) || left.StartsWith(right + Path.DirectorySeparatorChar, comparison)
            || right.StartsWith(left + Path.DirectorySeparatorChar, comparison);
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            foreach (var lease in active.ToArray()) lease.Released.TrySetCanceled();
            active.Clear();
        }
        finally { gate.Release(); gate.Dispose(); }
    }

    private sealed class Lease(DirectoryLeaseManager owner, string path) : IDisposable
    {
        private int disposed;
        public string Path { get; } = path;
        public TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) owner.Release(this);
        }
    }
}

