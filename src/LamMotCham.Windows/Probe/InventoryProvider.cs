using System.Text.Json;
using System.Text.Json.Nodes;
using LamMotCham.Windows.Infrastructure;

namespace LamMotCham.Windows.Probe;

/// <summary>
/// Thu thập và lưu tạm thông tin máy. Các nhóm của <see cref="InventoryScript"/> chạy song song rồi gộp lại;
/// các task kiểm tra trong cùng một lượt (và trong <c>maxAge</c>) dùng chung một lần thu thập.
/// </summary>
public sealed class InventoryProvider : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeSpan _maxAge;
    private readonly TimeSpan _timeout;
    private readonly Func<string, string, CancellationToken, Task<JsonObject>> _runGroup;
    private readonly CancellationTokenSource _disposed = new();
    private InventorySnapshot? _cached;
    private StableRead? _stable;

    public InventoryProvider(TimeSpan? maxAge = null, TimeSpan? timeout = null)
        : this(maxAge, timeout, null)
    {
    }

    /// <param name="runGroup">Cách đọc một nhóm (thay được khi kiểm thử).</param>
    internal InventoryProvider(TimeSpan? maxAge, TimeSpan? timeout, Func<string, string, CancellationToken, Task<JsonObject>>? runGroup)
    {
        _runGroup = runGroup ?? RunGroupAsync;
        _maxAge = maxAge ?? TimeSpan.FromMinutes(3);
        _timeout = timeout ?? TimeSpan.FromMinutes(3);
    }

    /// <summary>Số nhóm thu thập (để hiển thị tiến độ).</summary>
    public static int GroupCount => InventoryScript.Groups.Count;

    /// <summary>Bản đầy đủ gần nhất còn hạn, hoặc null.</summary>
    public InventorySnapshot? Current =>
        Volatile.Read(ref _cached) is { } c && DateTimeOffset.UtcNow - c.CollectedAt < _maxAge ? c : null;

    /// <summary>Buộc lần đọc kế tiếp thu thập lại (gọi sau khi thay đổi máy).</summary>
    public void Invalidate()
    {
        Volatile.Write(ref _stable, null);
        Volatile.Write(ref _cached, null);
    }

    /// <summary>
    /// Một tác vụ trong hàng đợi vừa thay đổi máy: lần đọc kế tiếp thu thập lại mọi nhóm, trừ nhóm không tác vụ nào
    /// làm thay đổi (<see cref="InventoryScript.StableGroup"/>), vì nhóm đó có thể mất vài phút.
    /// </summary>
    public void InvalidateAfterTask() => Volatile.Write(ref _cached, null);

    /// <summary>
    /// Đọc nền nhóm không đổi trong lúc cài phần mềm, để tới bước kiểm tra Windows Update không phải chờ.
    /// Gọi đầu lượt chạy. Lỗi thì tới lượt đọc lại như bình thường.
    /// </summary>
    public void Prewarm() => _ = GetStableAsync(InventoryScript.Groups.Single(g => g.Name == InventoryScript.StableGroup).Script);

    /// <summary>Thời gian đọc từng nhóm lần gần nhất, để ghi log.</summary>
    public IReadOnlyDictionary<string, TimeSpan> GroupTimes => _times;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TimeSpan> _times = new(StringComparer.Ordinal);

    private sealed record StableRead(Task<JsonObject> Work, long StartedAt)
    {
        public bool IsUsable =>
            System.Diagnostics.Stopwatch.GetElapsedTime(StartedAt) < TimeSpan.FromMinutes(60)
            && (!Work.IsCompleted || (Work.IsCompletedSuccessfully && !Failed(Work.Result)));

        /// <summary>Cả nhóm không chạy được (PowerShell lỗi, hết giờ) — khác với một phần nhỏ trong nhóm báo lỗi.</summary>
        private static bool Failed(JsonObject part) => part.All(p => p.Key == "errors");
    }

    private Task<JsonObject> GetStableAsync(string script)
    {
        while (true)
        {
            var current = Volatile.Read(ref _stable);
            if (current is { IsUsable: true })
            {
                return current.Work;
            }

            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var fresh = new StableRead(ReadAsync(start.Task), System.Diagnostics.Stopwatch.GetTimestamp());
            if (ReferenceEquals(Interlocked.CompareExchange(ref _stable, fresh, current), current))
            {
                start.SetResult();
                return fresh.Work;
            }

            start.SetCanceled(CancellationToken.None);
        }

        async Task<JsonObject> ReadAsync(Task started)
        {
            await started.ConfigureAwait(false);

            // Chạy nền nên cho lâu hơn; bên chờ có giới hạn riêng.
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token);
            cts.CancelAfter(TimeSpan.FromMinutes(10));
            return await TimedAsync(InventoryScript.StableGroup, script, cts.Token).ConfigureAwait(false);
        }
    }

    private async Task<JsonObject> TimedAsync(string name, string script, CancellationToken cancellationToken)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var part = await _runGroup(name, script, cancellationToken).ConfigureAwait(false);
        _times[name] = watch.Elapsed;
        return part;
    }

    private async Task<JsonObject> ReadGroupAsync(string name, string script, CancellationToken cancellationToken)
    {
        if (name != InventoryScript.StableGroup)
        {
            return await TimedAsync(name, script, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return await GetStableAsync(script).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            return new JsonObject { ["errors"] = new JsonArray($"{name}: {ex.Message}") };
        }
    }

    public Task<InventorySnapshot> GetAsync(CancellationToken cancellationToken) => GetAsync(null, cancellationToken);

    /// <param name="progress">Báo số nhóm đã xong (1..<see cref="GroupCount"/>).</param>
    /// <param name="cancellationToken">Hủy thu thập.</param>
    public async Task<InventorySnapshot> GetAsync(IProgress<int>? progress, CancellationToken cancellationToken)
    {
        if (Current is { } fresh)
        {
            return fresh;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Current is { } again)
            {
                return again;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_timeout);
            var done = 0;
            var parts = await Task.WhenAll(InventoryScript.Groups.Select(async g =>
            {
                var part = await ReadGroupAsync(g.Name, g.Script, cts.Token).ConfigureAwait(false);
                progress?.Report(Interlocked.Increment(ref done));
                return part;
            })).ConfigureAwait(false);

            var snapshot = QuickProbe.ToSnapshot(Merge(parts));
            Volatile.Write(ref _cached, snapshot);
            return snapshot;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Gộp kết quả các nhóm: trường của nhóm sau không ghi đè trường đã có; nối danh sách lỗi.</summary>
    public static JsonObject Merge(IEnumerable<JsonObject> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var merged = new JsonObject { ["source"] = "full" };
        var errors = new JsonArray();
        foreach (var part in parts)
        {
            foreach (var (key, value) in part.ToList())
            {
                if (key == "errors")
                {
                    if (value is JsonArray arr)
                    {
                        foreach (var e in arr)
                        {
                            errors.Add(e?.DeepClone());
                        }
                    }

                    continue;
                }

                if (!merged.ContainsKey(key))
                {
                    merged[key] = value?.DeepClone();
                }
            }
        }

        merged["errors"] = errors;
        return merged;
    }

    private static async Task<JsonObject> RunGroupAsync(string name, string script, CancellationToken cancellationToken)
    {
        try
        {
            using var doc = await PowerShellRunner.RunJsonAsync(script, cancellationToken).ConfigureAwait(false);
            return JsonNode.Parse(doc.RootElement.GetRawText()) as JsonObject ?? new JsonObject();
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or IOException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            return new JsonObject { ["errors"] = new JsonArray($"{name}: {ex.Message}") };
        }
    }

    public void Dispose()
    {
        _disposed.Cancel();
        _gate.Dispose();
    }
}
