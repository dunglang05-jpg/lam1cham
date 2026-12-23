using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using LamMotCham.Windows.Probe;
using Xunit;

namespace LamMotCham.Windows.Tests;

/// <summary>Đọc nền trạng thái Windows Update trong lúc cài phần mềm (23/12/2026: bước này từng đứng chờ 49–178 giây).</summary>
public sealed class InventoryPrewarmTests
{
    private sealed class Reader
    {
        private readonly ConcurrentDictionary<string, int> _calls = new();

        public TaskCompletionSource? StableGate { get; init; }

        public bool FailStableOnce { get; init; }

        public int Calls(string group) => _calls.GetValueOrDefault(group);

        public async Task<JsonObject> RunAsync(string name, string script, CancellationToken ct)
        {
            var n = _calls.AddOrUpdate(name, 1, (_, v) => v + 1);
            if (name == InventoryScript.Licensing)
            {
                if (StableGate is { } gate)
                {
                    await gate.Task.WaitAsync(ct);
                }

                if (FailStableOnce && n == 1)
                {
                    return new JsonObject { ["errors"] = new JsonArray(name + ": hỏng") };
                }
            }

            return new JsonObject { ["read_" + name] = n, ["errors"] = new JsonArray() };
        }
    }

    private static InventoryProvider Provider(Reader reader, TimeSpan? timeout = null) => new(null, timeout, reader.RunAsync);

    [Fact]
    public async Task Stable_group_is_read_once_per_run_while_the_rest_is_refreshed_after_each_change()
    {
        var reader = new Reader();
        using var provider = Provider(reader);

        provider.BeginRun();
        await provider.GetAsync(CancellationToken.None);
        provider.InvalidateAfterTask(softwareInstall: false);
        var second = await provider.GetAsync(CancellationToken.None);

        Assert.Equal(1, reader.Calls(InventoryScript.Licensing));
        Assert.Equal(1, reader.Calls(InventoryScript.Hardware));
        Assert.Equal(1, reader.Calls(InventoryScript.Security));
        Assert.Equal(2, reader.Calls(InventoryScript.Apps));
        Assert.Equal(2, second.Num("read_trangThai"));
        Assert.Equal(1, second.Num("read_" + InventoryScript.Licensing));

        // Cài diệt virus thì phần bảo mật phải đọc lại.
        provider.InvalidateAfterTask(softwareInstall: true);
        await provider.GetAsync(CancellationToken.None);
        Assert.Equal(2, reader.Calls(InventoryScript.Security));
        Assert.Equal(1, reader.Calls(InventoryScript.Hardware));
    }

    [Fact]
    public async Task Check_waits_only_for_the_groups_it_needs()
    {
        var gate = new TaskCompletionSource();
        using var provider = Provider(new Reader { StableGate = gate });

        var apps = await provider.GetAsync([InventoryScript.Apps], null, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, apps.Num("read_" + InventoryScript.Apps));

        var all = provider.GetAsync(CancellationToken.None);
        Assert.False(all.IsCompleted);
        gate.SetResult();
        await all;
    }

    [Fact]
    public async Task Checks_never_read_the_accounts_group_but_the_screen_does()
    {
        var reader = new Reader();
        using var provider = Provider(reader);

        provider.BeginRun();
        await provider.GetAsync([InventoryScript.State], null, CancellationToken.None);
        await provider.GetAsync(InventoryScript.CheckGroups, null, CancellationToken.None);
        Assert.Equal(0, reader.Calls(InventoryScript.Accounts));
        Assert.Equal(1, reader.Calls(InventoryScript.State));

        await provider.GetAsync(CancellationToken.None);
        Assert.Equal(1, reader.Calls(InventoryScript.Accounts));
    }

    [Fact]
    public void Every_group_but_accounts_is_available_to_checks()
    {
        Assert.Equal(
            InventoryScript.Groups.Select(g => g.Name).Where(n => n != InventoryScript.Accounts).Order(StringComparer.Ordinal),
            InventoryScript.CheckGroups.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Section_times_are_logged_and_kept_out_of_the_snapshot()
    {
        using var provider = new InventoryProvider(null, null, (name, _, _) => Task.FromResult(
            JsonNode.Parse("""{"x":1,"errors":[],"sectionMs":{"users":1500}}""")!.AsObject()));

        var s = await provider.GetAsync([InventoryScript.State], null, CancellationToken.None);

        Assert.Null(s.Obj("sectionMs"));
        Assert.Equal(TimeSpan.FromMilliseconds(1500), provider.GroupTimes[InventoryScript.State + "/users"]);
    }

    [Fact]
    public async Task A_new_run_or_manual_refresh_reads_everything_again()
    {
        var reader = new Reader();
        using var provider = Provider(reader);

        await provider.GetAsync(CancellationToken.None);
        provider.Invalidate();
        await provider.GetAsync(CancellationToken.None);

        Assert.Equal(2, reader.Calls(InventoryScript.Licensing));
    }

    [Fact]
    public async Task Check_joins_the_background_read_instead_of_starting_another()
    {
        var gate = new TaskCompletionSource();
        var reader = new Reader { StableGate = gate };
        using var provider = Provider(reader);

        provider.BeginRun();
        var read = provider.GetAsync(CancellationToken.None);
        Assert.False(read.IsCompleted);
        gate.SetResult();
        await read;

        Assert.Equal(1, reader.Calls(InventoryScript.Licensing));
    }

    [Fact]
    public async Task Failed_background_read_is_retried()
    {
        var reader = new Reader { FailStableOnce = true };
        using var provider = Provider(reader);

        provider.BeginRun();
        await provider.GetAsync(CancellationToken.None);
        provider.InvalidateAfterTask(softwareInstall: false);
        var s = await provider.GetAsync(CancellationToken.None);

        Assert.True(s.Num("read_" + InventoryScript.Licensing) >= 2);
        Assert.Null(s.ErrorFor(InventoryScript.Licensing));
    }

    [Fact]
    public async Task Slow_background_read_does_not_block_a_check_past_its_limit()
    {
        var reader = new Reader { StableGate = new TaskCompletionSource() };
        using var provider = Provider(reader, TimeSpan.FromMilliseconds(100));

        var s = await provider.GetAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.NotNull(s.ErrorFor(InventoryScript.Licensing));
        Assert.Equal(1, s.Num("read_trangThai"));
    }
}
