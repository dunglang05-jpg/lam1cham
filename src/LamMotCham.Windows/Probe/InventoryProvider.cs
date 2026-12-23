using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using LamMotCham.Windows.Infrastructure;

namespace LamMotCham.Windows.Probe;

/// <summary>
/// Thu thập và lưu tạm thông tin máy. Mỗi nhóm của <see cref="InventoryScript"/> được đọc và giữ riêng, chạy song song.
/// Trong một lượt chạy, chỉ nhóm bị tác vụ vừa xong làm thay đổi mới phải đọc lại, và bước kiểm tra chỉ chờ nhóm nó cần:
/// đọc lại hết mọi nhóm tốn 15–25 giây mỗi lần, 3 lần một lượt (đo trên máy GitHub 23/12/2026).
/// </summary>
public sealed class InventoryProvider : IDisposable
{
    private static readonly TimeSpan RunMaxAge = TimeSpan.FromMinutes(60);

    private readonly TimeSpan _maxAge;
    private readonly TimeSpan _timeout;
    private readonly Func<string, string, CancellationToken, Task<JsonObject>> _runGroup;
    private readonly CancellationTokenSource _disposed = new();
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Read> _reads = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, TimeSpan> _times = new(StringComparer.Ordinal);
    private bool _inRun;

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

    /// <summary>Thời gian đọc từng nhóm và từng phần trong nhóm ("nhóm/phần") lần gần nhất, để ghi log.</summary>
    public IReadOnlyDictionary<string, TimeSpan> GroupTimes => _times;

    /// <summary>Buộc lần đọc kế tiếp thu thập lại mọi nhóm (người dùng bấm làm mới, bắt đầu hoặc kết thúc lượt chạy).</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _inRun = false;
            _reads.Clear();
        }
    }

    /// <summary>
    /// Bắt đầu lượt chạy có thay đổi máy: bỏ dữ liệu cũ rồi đọc nền các nhóm không tác vụ nào làm thay đổi,
    /// để tới bước kiểm tra không phải chờ. Gọi <see cref="Invalidate"/> khi hết lượt.
    /// </summary>
    public void BeginRun()
    {
        lock (_gate)
        {
            _reads.Clear();
            _inRun = true;
            foreach (var g in InventoryScript.Groups.Where(g => g.Refresh == RefreshAfter.NextRun))
            {
                _ = Ensure(g);
            }
        }
    }

    /// <summary>Một tác vụ trong hàng đợi vừa thay đổi máy: bỏ dữ liệu của các nhóm bị ảnh hưởng.</summary>
    /// <param name="softwareInstall">Tác vụ là cài phần mềm.</param>
    public void InvalidateAfterTask(bool softwareInstall)
    {
        lock (_gate)
        {
            foreach (var g in InventoryScript.Groups)
            {
                if (g.Refresh == RefreshAfter.AnyChange || (softwareInstall && g.Refresh == RefreshAfter.SoftwareInstall))
                {
                    _reads.Remove(g.Name);
                }
            }
        }
    }

    public Task<InventorySnapshot> GetAsync(CancellationToken cancellationToken) => GetAsync(null, null, cancellationToken);

    /// <param name="progress">Báo số nhóm đã xong (1..<see cref="GroupCount"/>).</param>
    /// <param name="cancellationToken">Hủy chờ.</param>
    public Task<InventorySnapshot> GetAsync(IProgress<int>? progress, CancellationToken cancellationToken) => GetAsync(null, progress, cancellationToken);

    /// <summary>
    /// Đọc thông tin máy. Chỉ chờ các nhóm trong <paramref name="needed"/>; nhóm khác mà bước kiểm tra sau có thể cần
    /// (<see cref="InventoryScript.CheckGroups"/>) được đọc nền nếu chưa có hoặc hết hạn.
    /// </summary>
    /// <param name="needed">Tên các nhóm cần (hằng số của <see cref="InventoryScript"/>); null: mọi nhóm.</param>
    internal async Task<InventorySnapshot> GetAsync(IReadOnlyCollection<string>? needed, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        List<(string Name, Task<JsonObject> Work)> waits = [];
        lock (_gate)
        {
            foreach (var g in InventoryScript.Groups)
            {
                if (needed is null || needed.Contains(g.Name))
                {
                    waits.Add((g.Name, Ensure(g)));
                }
                else if (InventoryScript.CheckGroups.Contains(g.Name))
                {
                    _ = Ensure(g);
                }
            }
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(_timeout);
        var done = 0;
        var parts = await Task.WhenAll(waits.Select(async w =>
        {
            JsonObject part;
            try
            {
                part = await w.Work.WaitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex)
            {
                part = new JsonObject { ["errors"] = new JsonArray($"{w.Name}: {ex.Message}") };
            }

            progress?.Report(Interlocked.Increment(ref done));
            return part;
        })).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();
        return QuickProbe.ToSnapshot(Merge(parts));
    }

    /// <summary>Lần đọc còn dùng được của nhóm, hoặc bắt đầu đọc mới. Gọi khi đang giữ khóa.</summary>
    private Task<JsonObject> Ensure(InventoryGroup group)
    {
        if (_reads.TryGetValue(group.Name, out var read)
            && read.IsUsable(_inRun && group.Refresh != RefreshAfter.AnyChange ? RunMaxAge : _maxAge))
        {
            return read.Work;
        }

        var work = Task.Run(() => ReadAsync(group));
        _reads[group.Name] = new Read(work, Stopwatch.GetTimestamp());
        return work;
    }

    private async Task<JsonObject> ReadAsync(InventoryGroup group)
    {
        // Chạy nền nên cho lâu hơn; bên chờ có giới hạn riêng.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token);
        cts.CancelAfter(TimeSpan.FromMinutes(10));
        var watch = Stopwatch.StartNew();
        var part = await _runGroup(group.Name, group.Script, cts.Token).ConfigureAwait(false);
        _times[group.Name] = watch.Elapsed;

        // Thời gian từng phần chỉ để ghi log, không thuộc thông tin máy.
        if (part.Remove("sectionMs", out var sections) && sections is JsonObject ms)
        {
            foreach (var (name, value) in ms)
            {
                if (value is JsonValue v && v.TryGetValue<long>(out var elapsed))
                {
                    _times[$"{group.Name}/{name}"] = TimeSpan.FromMilliseconds(elapsed);
                }
            }
        }

        return part;
    }

    private sealed record Read(Task<JsonObject> Work, long StartedAt)
    {
        public bool IsUsable(TimeSpan maxAge) =>
            Stopwatch.GetElapsedTime(StartedAt) < maxAge
            && (!Work.IsCompleted || (Work.IsCompletedSuccessfully && !Failed(Work.Result)));

        /// <summary>Cả nhóm không chạy được (PowerShell lỗi, hết giờ) — khác với một phần nhỏ trong nhóm báo lỗi.</summary>
        private static bool Failed(JsonObject part) => part.All(p => p.Key == "errors");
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
    }
}
