using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using LamMotCham.Windows.Probe;
using Xunit;

namespace LamMotCham.Windows.Tests;

/// <summary>Đọc nền trạng thái Windows Update trong lúc cài phần mềm (23/12/2026: bước này đứng chờ 49–178 giây).</summary>
public sealed class InventoryPrewarmTests
{
    private sealed class Reader
    {
        private readonly ConcurrentDictionary<string, int> _calls = new();

        public TaskCompletionSource? StableGate { get; init; }

        public bool FailStableOnce { get; init; }

        public int Calls(string group) => _calls.GetValueOrDefault(group);

        public int OtherCalls => _calls.Where(c => c.Key != InventoryScript.StableGroup).Sum(c => c.Value);

        public async Task<JsonObject> RunAsync(string name, string script, CancellationToken ct)
        {
            var n = _calls.AddOrUpdate(name, 1, (_, v) => v + 1);
            if (name == InventoryScript.StableGroup)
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
        var others = InventoryProvider.GroupCount - 1;

        provider.Prewarm();
        await provider.GetAsync(CancellationToken.None);
        provider.InvalidateAfterTask();
        var second = await provider.GetAsync(CancellationToken.None);

        Assert.Equal(1, reader.Calls(InventoryScript.StableGroup));
        Assert.Equal(2 * others, reader.OtherCalls);
        Assert.Equal(2, second.Num("read_cauHinh"));
        Assert.Equal(1, second.Num("read_" + InventoryScript.StableGroup));
    }

    [Fact]
    public async Task A_new_run_or_manual_refresh_reads_everything_again()
    {
        var reader = new Reader();
        using var provider = Provider(reader);

        await provider.GetAsync(CancellationToken.None);
        provider.Invalidate();
        await provider.GetAsync(CancellationToken.None);

        Assert.Equal(2, reader.Calls(InventoryScript.StableGroup));
    }

    [Fact]
    public async Task Check_joins_the_background_read_instead_of_starting_another()
    {
        var gate = new TaskCompletionSource();
        var reader = new Reader { StableGate = gate };
        using var provider = Provider(reader);

        provider.Prewarm();
        var read = provider.GetAsync(CancellationToken.None);
        Assert.False(read.IsCompleted);
        gate.SetResult();
        await read;

        Assert.Equal(1, reader.Calls(InventoryScript.StableGroup));
    }

    [Fact]
    public async Task Failed_background_read_is_retried()
    {
        var reader = new Reader { FailStableOnce = true };
        using var provider = Provider(reader);

        provider.Prewarm();
        await provider.GetAsync(CancellationToken.None);
        provider.InvalidateAfterTask();
        var s = await provider.GetAsync(CancellationToken.None);

        Assert.True(s.Num("read_" + InventoryScript.StableGroup) >= 2);
        Assert.Null(s.ErrorFor(InventoryScript.StableGroup));
    }

    [Fact]
    public async Task Slow_background_read_does_not_block_a_check_past_its_limit()
    {
        var reader = new Reader { StableGate = new TaskCompletionSource() };
        using var provider = Provider(reader, TimeSpan.FromMilliseconds(100));

        var s = await provider.GetAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.NotNull(s.ErrorFor(InventoryScript.StableGroup));
        Assert.Equal(1, s.Num("read_cauHinh"));
    }
}
