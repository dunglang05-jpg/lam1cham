using System.Collections.Concurrent;
using System.Diagnostics;

namespace LamMotCham.Windows.Software;

/// <summary>File cài đã tải trước, kèm thời gian trình cài phải chờ thêm khi lấy ra.</summary>
public sealed record PrefetchedFile(DownloadedFile File, string Note, TimeSpan Waited);

/// <summary>
/// Tải trước file cài của các ứng dụng cài bằng link trong lúc ứng dụng khác đang cài (PO duyệt 01/11/2026),
/// để lúc tới lượt chỉ còn kiểm tra chữ ký và chạy trình cài. Chỉ tải, không chạy gì;
/// chữ ký số vẫn được kiểm tra ngay trước khi cài. Tải lỗi thì bỏ qua — lúc cài sẽ tải lại như bình thường.
/// Mỗi lượt chạy một bộ tải trước; hết lượt thì hủy và xóa file chưa dùng.
/// </summary>
public sealed class LinkPrefetcher : IDisposable
{
    /// <summary>Số file tải cùng lúc.</summary>
    public const int MaxParallel = 3;

    /// <summary>Không tải trước khi ổ hệ thống còn ít hơn mức này (file tải trước nằm chờ trên ổ).</summary>
    public const long MinFreeBytes = 10L * 1024 * 1024 * 1024;

    private static LinkPrefetcher? _current;

    private readonly ConcurrentDictionary<DirectInstallTask, Job> _jobs = new(ReferenceEqualityComparer.Instance);
    private readonly SemaphoreSlim _slots = new(MaxParallel, MaxParallel);
    private readonly CancellationTokenSource _cts = new();
    private readonly Func<DirectInstallTask, Action<long, long?>, CancellationToken, Task<(DownloadedFile? File, string Note)>> _download;
    private readonly Func<DownloadedFile, bool> _isTrusted;
    private readonly SemaphoreSlim _prepareSlots = new(2, 2);
    private int _disposed;

    /// <param name="isTrusted">Kiểm tra chữ ký sớm để biết link có dùng được không; lúc cài vẫn kiểm tra lại.</param>
    public LinkPrefetcher(
        Func<DirectInstallTask, Action<long, long?>, CancellationToken, Task<(DownloadedFile? File, string Note)>>? download = null,
        Func<DownloadedFile, bool>? isTrusted = null)
    {
        _download = download ?? DownloadAsync;
        _isTrusted = isTrusted ?? (f => Authenticode.Check(f.Path).IsTrusted);
    }

    /// <summary>Bộ tải trước của lượt chạy hiện tại (null khi không có lượt nào).</summary>
    public static LinkPrefetcher? Current => Volatile.Read(ref _current);

    /// <summary>Bắt đầu một lượt: tải trước cho các ứng dụng sẽ cài bằng link (theo thứ tự cài).</summary>
    public static LinkPrefetcher Begin(IEnumerable<AppInstallTask> apps, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(apps);
        var prefetcher = new LinkPrefetcher();
        Interlocked.Exchange(ref _current, prefetcher)?.Dispose();
        var queue = apps.ToList();
        foreach (var app in queue.Where(a => !a.PrefersLink))
        {
            _ = prefetcher.PrepareWinGetAsync(app);
        }

        if (!HasRoomOnSystemDrive())
        {
            log?.Invoke("Ổ hệ thống còn dưới 10 GB: không tải trước, mỗi ứng dụng tải lúc tới lượt.");
            return prefetcher;
        }

        var started = prefetcher.Start(queue.Where(a => a.PrefersLink));
        if (started > 0)
        {
            log?.Invoke($"Tải trước {started} file cài (tối đa {MaxParallel} file cùng lúc) trong lúc cài.");
        }

        return prefetcher;
    }

    /// <summary>Kết thúc lượt: hủy tải dở và xóa file chưa dùng.</summary>
    public static void End(LinkPrefetcher prefetcher)
    {
        ArgumentNullException.ThrowIfNull(prefetcher);
        Interlocked.CompareExchange(ref _current, null, prefetcher);
        prefetcher.Dispose();
    }

    /// <summary>File của task này đang tải dở (hoặc đang chờ tới lượt tải).</summary>
    internal bool IsPending(DirectInstallTask task) => _jobs.TryGetValue(task, out var job) && !job.Work!.IsCompleted;

    /// <summary>File của task này đã tải xong và chưa được lấy ra.</summary>
    internal bool IsReady(DirectInstallTask task) =>
        _jobs.TryGetValue(task, out var job) && job.Work!.IsCompletedSuccessfully && job.Work.Result.File is not null;

    /// <summary>
    /// Chạy trước các lệnh winget chỉ đọc (list, show) trong lúc ứng dụng khác đang cài, tối đa 2 ứng dụng cùng lúc.
    /// Lỗi thì bỏ qua: tới lượt sẽ kiểm tra lại như bình thường.
    /// </summary>
    private async Task PrepareWinGetAsync(AppInstallTask app)
    {
        try
        {
            await app.PrepareWinGetAsync(_prepareSlots, _cts.Token).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Chuẩn bị trước chỉ là tăng tốc.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            // Tới lượt sẽ kiểm tra lại.
        }
    }

    private bool IsTrustedSafely(DownloadedFile file)
    {
        try
        {
            return _isTrusted(file);
        }
#pragma warning disable CA1031 // Kiểm tra sớm chỉ để chuẩn bị dự phòng; kết quả quyết định là lần kiểm tra ngay trước khi cài.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            return true;
        }
    }

    internal int Start(IEnumerable<DirectInstallTask> tasks) => Start(tasks.Select(t => ((AppInstallTask?)null, t)));

    internal int Start(IEnumerable<AppInstallTask> apps) => Start(apps.Select(a => ((AppInstallTask?)a, a.Direct!)));

    /// <summary>Xếp hàng tải cho từng task. Trả về số task đã xếp hàng.</summary>
    private int Start(IEnumerable<(AppInstallTask? App, DirectInstallTask Direct)> items)
    {
        var count = 0;
        foreach (var (app, task) in items)
        {
            if (!task.IsAutomatic || _jobs.ContainsKey(task))
            {
                continue;
            }

            var job = new Job(task.SelectedVariant);
            job.Work = RunAsync(app, task, job);
            _jobs[task] = job;
            count++;
        }

        return count;
    }

    /// <summary>
    /// Lấy file đã tải trước cho task (chờ nếu đang tải). Null nếu không tải trước, tải lỗi,
    /// hoặc người dùng đã đổi phiên bản — khi đó task tự tải như bình thường.
    /// </summary>
    /// <param name="onBytes">Trong lúc chờ file đang tải trước, báo số byte đã tải và tổng dung lượng (khoảng 0,5 giây một lần).</param>
    public async Task<PrefetchedFile?> TakeAsync(DirectInstallTask task, CancellationToken cancellationToken, Action<long, long?>? onBytes = null)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (!_jobs.TryRemove(task, out var job))
        {
            return null;
        }

        var watch = Stopwatch.StartNew();
        (DownloadedFile? File, string Note) result;
        try
        {
            var work = job.Work!;
            while (onBytes is not null && !work.IsCompleted)
            {
                try
                {
                    onBytes(job.Bytes, job.Total);
                }
#pragma warning disable CA1031 // Hiển thị tiến độ là việc phụ: không được làm hỏng việc cài.
                catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
                {
                    onBytes = null;
                }

                await Task.WhenAny(work, Task.Delay(500, cancellationToken)).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            result = await work.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            DisposeWhenDone(job);
            throw;
        }

        if (result.File is null)
        {
            return null;
        }

        if (!ReferenceEquals(job.Variant, task.SelectedVariant))
        {
            result.File.Dispose();
            return null;
        }

        return new PrefetchedFile(result.File, result.Note, watch.Elapsed);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _cts.Cancel();
        foreach (var task in _jobs.Keys.ToList())
        {
            if (_jobs.TryRemove(task, out var job))
            {
                DisposeWhenDone(job);
            }
        }
    }

    private async Task<(DownloadedFile? File, string Note)> RunAsync(AppInstallTask? app, DirectInstallTask task, Job job)
    {
        await Task.Yield();
        var token = _cts.Token;
        try
        {
            await _slots.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return (null, "");
        }

        try
        {
            var result = await _download(task, job.OnBytes, token).ConfigureAwait(false);

            // Link chắc chắn không dùng được (K-Lite: file không có chữ ký): chuẩn bị WinGet ngay, không đợi tới lượt mới biết.
            if (app is not null && result.File is { } file && task.EffectiveKind != InstallKind.Zip && !IsTrustedSafely(file))
            {
                _ = PrepareWinGetAsync(app);
            }

            return result;
        }
#pragma warning disable CA1031 // Tải trước chỉ là tăng tốc: lỗi bất kỳ thì lúc cài tải lại như bình thường.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            return (null, "");
        }
        finally
        {
            _slots.Release();
        }
    }

    private static async Task<(DownloadedFile? File, string Note)> DownloadAsync(DirectInstallTask task, Action<long, long?> onBytes, CancellationToken token)
    {
        // Đã có trên máy thì lúc tới lượt sẽ báo "Đã cài sẵn": không tải phí.
        if (InstallDetector.FindEvidence(task.Package) is not null)
        {
            return (null, "");
        }

        var (url, note) = await task.ResolveAsync(token).ConfigureAwait(false);
        return url is null
            ? (null, note)
            : (await LinkDownloader.DownloadAsync(url, task.EffectiveKind, token, onBytes).ConfigureAwait(false), note);
    }

    private static void DisposeWhenDone(Job job) =>
        _ = job.Work!.ContinueWith(
            t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    t.Result.File?.Dispose();
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private static bool HasRoomOnSystemDrive()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            return drive.AvailableFreeSpace >= MinFreeBytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    private sealed class Job(PackageVariant? variant)
    {
        private long _bytes;
        private long _total = -1;

        public PackageVariant? Variant { get; } = variant;

        public long Bytes => Interlocked.Read(ref _bytes);

        public long? Total => Interlocked.Read(ref _total) is >= 0 and var t ? t : (long?)null;

        public void OnBytes(long bytes, long? total)
        {
            Interlocked.Exchange(ref _bytes, bytes);
            Interlocked.Exchange(ref _total, total ?? -1);
        }

        public Task<(DownloadedFile? File, string Note)>? Work { get; set; }
    }
}
