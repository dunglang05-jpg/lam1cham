using LamMotCham.Core.Logging;
using LamMotCham.Core.Processes;
using LamMotCham.Core.Tasks;
using LamMotCham.Windows.Infrastructure;

namespace LamMotCham.Windows.Software;

/// <summary>
/// Cài một gói qua WinGet. Mã thoát 0 chưa đủ: chỉ báo SUCCESS khi <c>winget list</c> xác nhận gói đã có
/// (UI/UX Handoff mục 8). Không cưỡng chế dừng trình cài đặt khi người dùng hủy.
/// </summary>
public sealed class WinGetInstallTask : ITaskModule, IDescribesCurrentState
{
    /// <summary>Phiên bản WinGet tối thiểu đã thử với các tham số đang dùng.</summary>
    public static readonly Version MinimumWinGet = new(1, 6);

    private readonly WinGetClient _client;
    private Task<Preflight>? _prepared;
    private bool? _hasPreferredLocale;

    public WinGetInstallTask(SoftwarePackage package, WinGetClient client)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(client);
        if (!package.UsesWinGet)
        {
            throw new ArgumentException("Gói không có mã WinGet và nhà phát hành để cài bằng WinGet.", nameof(package));
        }

        Package = package;
        PackageId = package.WinGetId!;
        _client = client;
        Descriptor = new TaskDescriptor
        {
            Id = "sw." + package.Key,
            DisplayName = package.Name,
            Version = 1,
            Risk = RiskLevel.SoftwareChange,
            Privilege = package.MachineWide ? PrivilegeLevel.Administrator : PrivilegeLevel.User,
            Kind = TaskKind.Installer,
            Timeout = TimeSpan.FromMinutes(30),
            Retry = new RetryPolicy { MaxAttempts = 3, InitialDelay = TimeSpan.FromSeconds(10), BackoffFactor = 2, MaxDelay = TimeSpan.FromSeconds(60) },
            Rollback = RollbackSupport.Supported,
            RollbackNote = "Gỡ bằng winget uninstall.",
            AllowForcedStop = false,
        };
    }

    public SoftwarePackage Package { get; }

    /// <summary>Package ID WinGet (đã kiểm tra an toàn khi đọc danh mục).</summary>
    public string PackageId { get; }

    /// <summary>Ngôn ngữ ưu tiên khi cài (QĐ-006: dùng bản tiếng Việt nếu gói có).</summary>
    public const string PreferredLocale = "vi-VN";

    public TaskDescriptor Descriptor { get; }

    /// <summary>Kết quả kiểm tra trước khi cài. <c>HasPreferredLocale</c> null: không biết, cứ thử bản tiếng Việt.</summary>
    private sealed record Preflight(PreconditionResult Result, bool? HasPreferredLocale)
    {
        public long At { get; } = System.Diagnostics.Stopwatch.GetTimestamp();

        /// <summary>
        /// Chỉ dùng lại kết quả rõ ràng và còn mới. Kiểm tra trước báo lỗi (ví dụ nguồn WinGet đang bận) thì tới lượt kiểm tra lại,
        /// để không bỏ qua ứng dụng vì lỗi nhất thời lúc chạy nền.
        /// </summary>
        public bool IsUsable =>
            Result.Outcome is PreconditionOutcome.Met or PreconditionOutcome.AlreadyInDesiredState
            && System.Diagnostics.Stopwatch.GetElapsedTime(At) < TimeSpan.FromMinutes(15);
    }

    /// <summary>Chạy trước phần kiểm tra (chỉ đọc) trong lúc ứng dụng khác đang cài. Kết quả chỉ dùng cho một lần kiểm tra.</summary>
    internal Task PrepareAsync(SemaphoreSlim slots, CancellationToken cancellationToken)
    {
        // Ghi lại ngay (kể cả khi còn chờ lượt chạy) để tới lượt cài không chạy trùng các lệnh này.
        var work = RunAsync();
        Volatile.Write(ref _prepared, work);
        return work;

        async Task<Preflight> RunAsync()
        {
            await Task.Yield();
            await slots.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await PreflightAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                slots.Release();
            }
        }
    }

    public async Task<PreconditionResult> CheckPreconditionsAsync(TaskContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Preflight? preflight = null;
        if (Interlocked.Exchange(ref _prepared, null) is { } prepared)
        {
            try
            {
                preflight = await prepared.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Kiểm tra trước lỗi thì kiểm tra lại từ đầu.
            catch (Exception ex) when (ex is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                context.Log.Info($"Kiểm tra trước qua WinGet chưa xong ({ex.GetType().Name}); kiểm tra lại.", Descriptor.Id);
            }
        }

        var early = preflight is { IsUsable: true };
        if (!early)
        {
            preflight = await PreflightAsync(cancellationToken).ConfigureAwait(false);
        }

        _hasPreferredLocale = preflight!.HasPreferredLocale ?? _hasPreferredLocale;
        context.Log.Info($"Kiểm tra trước khi cài qua WinGet: chờ {watch.Elapsed.TotalSeconds:0} giây{(early ? " (đã kiểm tra trước)" : "")}.", Descriptor.Id);
        return preflight.Result;
    }

    private async Task<Preflight> PreflightAsync(CancellationToken cancellationToken)
    {
        if (await FindProblemOrInstalledAsync(cancellationToken).ConfigureAwait(false) is { } early)
        {
            return new Preflight(early, null);
        }

        // Hai lệnh chỉ đọc độc lập: chạy cùng lúc.
        var publisher = _client.CheckPublisherAsync(Package, cancellationToken);
        var locale = _client.HasInstallerForLocaleAsync(PackageId, PreferredLocale, cancellationToken);
        await Task.WhenAll(publisher, locale).ConfigureAwait(false);
        var problem = await publisher.ConfigureAwait(false);
        return new Preflight(
            problem is null ? PreconditionResult.Met() : PreconditionResult.NotMet(problem),
            await locale.ConfigureAwait(false));
    }

    /// <summary>Lý do không cài hoặc "đã cài sẵn"; null nếu cần cài.</summary>
    private async Task<PreconditionResult?> FindProblemOrInstalledAsync(CancellationToken cancellationToken)
    {
        var version = WinGetClient.ParseVersion(await _client.GetVersionAsync(cancellationToken).ConfigureAwait(false));
        if (version is null)
        {
            return PreconditionResult.NotSupported(
                "WinGet không khả dụng. Chưa cài gói này. Mở Microsoft Store, cập nhật App Installer rồi kiểm tra lại.");
        }

        if (version < MinimumWinGet)
        {
            return PreconditionResult.NotSupported($"WinGet v{version} quá cũ (cần từ v{MinimumWinGet}). Cập nhật App Installer từ Microsoft Store.");
        }

        // Gói cài theo người dùng mà ứng dụng chạy bằng tài khoản khác thì sẽ cài nhầm vào tài khoản đó.
        if (!Package.MachineWide && UserContext.DifferentUserReason is { } otherUser)
        {
            return PreconditionResult.NotMet(otherUser);
        }

        // Registry nhanh hơn một lệnh winget list vài giây; không thấy thì vẫn hỏi WinGet.
        if (InstallDetector.FindEvidence(Package) is { } found)
        {
            return PreconditionResult.AlreadyInDesiredState($"Đã cài sẵn ({found}).");
        }

        var presence = await _client.GetPresenceAsync(PackageId, cancellationToken).ConfigureAwait(false);
        return presence.Presence == InstallPresence.Installed ? PreconditionResult.AlreadyInDesiredState("Đã cài sẵn.") : null;
    }

    public async Task<ExecuteResult> ExecuteAsync(TaskContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        // QĐ-001 Q-04: toàn máy khi gói hỗ trợ, ngược lại để WinGet cài theo phạm vi mặc định của gói.
        // QĐ-006: ưu tiên bản tiếng Việt; gói không có bản tiếng Việt thì cài bản mặc định.
        ProcessResult? result = null;
        foreach (var (machineScope, locale) in Attempts(Package.MachineWide, _hasPreferredLocale != false))
        {
            if (!machineScope && Package.MachineWide && result is not null && UserContext.DifferentUserReason is { } otherUser)
            {
                return ExecuteResult.Failed("Gói không hỗ trợ cài cho toàn máy. " + otherUser, errorCode: result.ExitCodeHex);
            }

            if (result is not null)
            {
                context.Log.Warning(
                    $"Không có bộ cài phù hợp ({(locale is null ? "bỏ yêu cầu tiếng Việt" : "thử lại")}{(machineScope ? "" : ", cài theo phạm vi mặc định")}).",
                    Descriptor.Id);
            }

            result = await InstallAsync(context, machineScope, locale, cancellationToken).ConfigureAwait(false);
            if (result.ExitCode != WinGetClient.NoApplicableInstaller)
            {
                break;
            }
        }

        if (result is null)
        {
            return ExecuteResult.Failed("Không chạy được WinGet.");
        }

        if (result.ExitCode == 0)
        {
            return ExecuteResult.Completed("WinGet báo cài xong (mã thoát 0).");
        }

        var info = WinGetClient.Describe(result.ExitCode);
        context.Log.Warning($"winget thoát với {result.ExitCodeHex}: {info.Message}", Descriptor.Id);
        if (info.NeedsReboot)
        {
            return ExecuteResult.RebootRequired($"{info.Message} (mã {result.ExitCodeHex})");
        }

        return info.CountsAsInstalled
            ? ExecuteResult.Completed($"{info.Message} (mã {result.ExitCodeHex})")
            : ExecuteResult.Failed(info.Message, info.IsTransient, result.ExitCodeHex);
    }

    /// <summary>Thứ tự thử: (toàn máy, tiếng Việt) → (toàn máy) → (mặc định, tiếng Việt) → (mặc định).</summary>
    /// <param name="tryPreferredLocale">false khi đã biết gói không có bản tiếng Việt: bỏ các lần thử chắc chắn hỏng.</param>
    internal static IReadOnlyList<(bool MachineScope, string? Locale)> Attempts(bool machineWide, bool tryPreferredLocale = true) =>
        (machineWide, tryPreferredLocale) switch
        {
            (true, true) => [(true, PreferredLocale), (true, null), (false, PreferredLocale), (false, null)],
            (true, false) => [(true, null), (false, null)],
            (false, true) => [(false, PreferredLocale), (false, null)],
            (false, false) => [(false, null)],
        };

    private async Task<ProcessResult> InstallAsync(TaskContext context, bool machineScope, string? locale, CancellationToken cancellationToken)
    {
        context.Log.Info(
            $"winget install --id {PackageId} --exact --source winget --silent" + (locale is null ? "" : " --locale " + locale) + (machineScope ? " --scope machine" : ""),
            Descriptor.Id);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        ProcessResult result;
        using (InstallProgress.Pulse(context, ProgressSteps.Execute, InstallProgress.BeforeVerify, TimeSpan.FromSeconds(60), "Đang cài qua WinGet"))
        {
            result = await _client.InstallAsync(PackageId, machineScope, locale, cancellationToken).ConfigureAwait(false);
        }
        context.Log.Info($"winget install thoát với {result.ExitCodeHex} sau {watch.Elapsed.TotalSeconds:0} giây (gồm tải và cài).", Descriptor.Id);
        return result;
    }

    public async Task<VerifyResult> VerifyAsync(TaskContext context, CancellationToken cancellationToken)
    {
        if (InstallDetector.FindEvidence(Package) is { } found)
        {
            return VerifyResult.Passed($"Đã thấy {found} trên máy.");
        }

        var presence = await _client.GetPresenceAsync(PackageId, cancellationToken).ConfigureAwait(false);
        return presence.Presence switch
        {
            InstallPresence.Installed => VerifyResult.Passed($"WinGet xác nhận đã cài {PackageId}."),
            InstallPresence.NotInstalled => VerifyResult.Attention("Cần chú ý — chưa xác minh ứng dụng sau cài: WinGet chưa thấy gói trên máy."),
            _ => VerifyResult.Inconclusive(presence.Detail ?? "Không đọc được danh sách ứng dụng."),
        };
    }

    public async Task<VerifyResult> RollbackAsync(TaskContext context, CancellationToken cancellationToken)
    {
        var result = await _client.UninstallAsync(PackageId, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0
            ? VerifyResult.Passed("Đã gỡ.")
            : VerifyResult.Failed($"Gỡ không thành công ({result.ExitCodeHex}).");
    }

    public async Task<string> DescribeCurrentStateAsync(CancellationToken cancellationToken)
    {
        if (!_client.IsAvailable)
        {
            return "Chưa kiểm tra";
        }

        var presence = await _client.GetPresenceAsync(PackageId, cancellationToken).ConfigureAwait(false);
        return presence.Presence switch
        {
            InstallPresence.Installed => "Đã cài",
            InstallPresence.NotInstalled => "Chưa phát hiện",
            _ => "Chưa kiểm tra",
        };
    }
}
