using System.Diagnostics;
using LamMotCham.Core.Processes;
using LamMotCham.Core.Tasks;
using Xunit;

namespace LamMotCham.Core.Tests;

/// <summary>Cài trước ứng dụng đã tải xong thay vì đứng chờ mạng (PO yêu cầu giảm thời gian cài 23/12/2026).</summary>
public sealed class InstallOrderTests
{
    private static FakeTask Recorded(string id, List<string> ran, TaskKind kind = TaskKind.Installer, params string[] dependsOn)
    {
        var task = new FakeTask(id, kind, dependsOn);
        task.Execute = (_, _) =>
        {
            ran.Add(id);
            return Task.FromResult(ExecuteResult.Completed());
        };
        return task;
    }

    [Fact]
    public async Task Ready_installer_runs_while_the_first_one_is_downloading()
    {
        var ran = new List<string>();
        var big = Recorded("big", ran);
        var alsoWaiting = Recorded("waiting", ran);
        var small = Recorded("small", ran);
        big.IsWaitingForDownload = true;
        alsoWaiting.IsWaitingForDownload = true;
        small.CanRunEarly = true;

        var report = await Factory.Orchestrator(out _).RunAsync([big, alsoWaiting, small]);

        Assert.Equal(["small", "big", "waiting"], ran);
        Assert.True(report.AllSucceeded);

        // Báo cáo vẫn theo thứ tự người dùng chọn.
        Assert.Equal(["big", "waiting", "small"], report.Tasks.Select(t => t.TaskId));
    }

    [Fact]
    public async Task Order_is_kept_when_nothing_is_waiting()
    {
        var ran = new List<string>();
        var a = Recorded("a", ran);
        var b = Recorded("b", ran);
        b.CanRunEarly = true;

        await Factory.Orchestrator(out _).RunAsync([a, b]);

        Assert.Equal(["a", "b"], ran);
    }

    [Fact]
    public async Task Never_jumps_over_other_kinds_of_tasks_or_dependencies()
    {
        var ran = new List<string>();
        var first = Recorded("first", ran);
        var child = Recorded("child", ran, TaskKind.Installer, "first");
        var setting = Recorded("setting", ran, TaskKind.Configuration);
        var after = Recorded("after", ran);
        first.IsWaitingForDownload = true;
        child.CanRunEarly = true;
        after.CanRunEarly = true;

        await Factory.Orchestrator(out _).RunAsync([first, child, setting, after]);

        Assert.Equal(["first", "child", "setting", "after"], ran);
    }

    [Fact]
    public async Task Installer_is_done_when_it_exits_even_if_it_left_an_app_open()
    {
        // Trình cài mở luôn ứng dụng rồi thoát: ứng dụng con thừa hưởng output nên cách chờ cũ đứng tới khi nó đóng.
        var windows = OperatingSystem.IsWindows();
        var shell = windows ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/sh";
        string[] args = windows ? ["/c", "start", "/b", "ping", "-n", "15", "127.0.0.1"] : ["-c", "sleep 15 & exit 0"];
        var watch = Stopwatch.StartNew();

        var code = await ProcessRunner.RunInstallerAsync(shell, args);

        Assert.Equal(0, code);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"Chờ {watch.Elapsed.TotalSeconds:0} giây.");
    }

    [Fact]
    public async Task Installer_exit_code_is_returned()
    {
        var windows = OperatingSystem.IsWindows();
        var shell = windows ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/sh";

        Assert.Equal(7, await ProcessRunner.RunInstallerAsync(shell, [windows ? "/c" : "-c", "exit 7"]));
    }
}
