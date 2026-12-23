using LamMotCham.Core.Logging;

namespace LamMotCham.Core.Tasks;

/// <summary>Ngữ cảnh truyền cho task trong một lần chạy.</summary>
/// <summary>Tiến độ trong một task: phần đã xong (0..1, null nếu không biết) và việc đang làm.</summary>
public sealed record TaskProgress(double? Fraction, string? Text);

/// <summary>
/// Mốc tiến độ chung để thanh không bao giờ lùi trong một lần chạy task:
/// kiểm tra → thực hiện (task tự báo chi tiết trong khoảng [Execute, Verify)) → xác minh.
/// </summary>
public static class ProgressSteps
{
    public const double Check = 0.02;

    public const double Execute = 0.15;

    public const double Verify = 0.95;
}

public sealed record TaskContext(IRunLogger Log, int Attempt, IProgress<TaskProgress>? Progress = null)
{
    /// <summary>Báo tiến độ bên trong task (ví dụ "Đang tải 45%") để thanh tiến trình chạy liên tục.</summary>
    /// <remarks>Báo tiến độ chỉ để hiển thị: lỗi bất kỳ ở đây bị bỏ qua, không bao giờ làm hỏng tác vụ.</remarks>
    public void Report(double? fraction, string? text)
    {
        try
        {
            Progress?.Report(new TaskProgress(fraction is { } f && !double.IsNaN(f) ? Math.Clamp(f, 0, 1) : null, text));
        }
#pragma warning disable CA1031 // Hiển thị tiến độ là việc phụ.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            Log.Warning($"Không cập nhật được tiến độ: {ex.GetType().Name}: {ex.Message}");
        }
    }
}

/// <summary>
/// Hợp đồng một task độc lập. Orchestrator gọi theo thứ tự:
/// CheckPreconditions → Execute (nếu cần) → Verify. Chỉ Verify đạt mới cho ra SUCCESS.
/// </summary>
/// <remarks>
/// Task phải tôn trọng <see cref="CancellationToken"/>, không chặn UI thread, không ghép input vào shell,
/// và không tự khởi động lại máy.
/// </remarks>
public interface ITaskModule
{
    TaskDescriptor Descriptor { get; }

    Task<PreconditionResult> CheckPreconditionsAsync(TaskContext context, CancellationToken cancellationToken);

    Task<ExecuteResult> ExecuteAsync(TaskContext context, CancellationToken cancellationToken);

    Task<VerifyResult> VerifyAsync(TaskContext context, CancellationToken cancellationToken);

    /// <summary>
    /// Khôi phục trạng thái trước khi Execute. Orchestrator không tự gọi trong MVP (xem Q-17);
    /// chỉ chạy khi người dùng chủ động yêu cầu hoàn tác.
    /// </summary>
    Task<VerifyResult> RollbackAsync(TaskContext context, CancellationToken cancellationToken);
}

/// <summary>
/// Trình cài có thể đang chờ file tải về. Hàng đợi dùng thông tin này để cài trước ứng dụng đã sẵn sàng
/// thay vì đứng chờ mạng; vẫn chỉ chạy một trình cài tại một thời điểm.
/// </summary>
public interface IInstallReadiness
{
    /// <summary>File cài đang tải dở: chạy ngay thì chỉ đứng chờ.</summary>
    bool IsWaitingForDownload { get; }

    /// <summary>Chạy được ngay mà không cần chờ tải trước hay chờ người bấm, nên được phép lên trước.</summary>
    bool CanRunEarly { get; }
}

/// <summary>Lớp cơ sở cho task chỉ đọc: không có Execute thay đổi hệ thống và không có rollback.</summary>
public abstract class ReadOnlyCheckTask : ITaskModule
{
    public abstract TaskDescriptor Descriptor { get; }

    public virtual Task<PreconditionResult> CheckPreconditionsAsync(TaskContext context, CancellationToken cancellationToken) =>
        Task.FromResult(PreconditionResult.Met());

    /// <summary>Task chỉ đọc không thay đổi gì; việc đọc thực hiện trong Verify.</summary>
    public Task<ExecuteResult> ExecuteAsync(TaskContext context, CancellationToken cancellationToken) =>
        Task.FromResult(ExecuteResult.Completed());

    public abstract Task<VerifyResult> VerifyAsync(TaskContext context, CancellationToken cancellationToken);

    public Task<VerifyResult> RollbackAsync(TaskContext context, CancellationToken cancellationToken) =>
        Task.FromResult(VerifyResult.Passed("Task chỉ đọc, không có gì để hoàn tác."));
}
