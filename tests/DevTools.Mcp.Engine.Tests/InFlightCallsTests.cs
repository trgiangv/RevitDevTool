using DevTools.Mcp.Engine.Hosting;

namespace DevTools.Mcp.Engine.Tests;

[TestClass]
public sealed class InFlightCallsTests
{
    [TestMethod]
    public async Task Compacts_once_when_idle_after_start()
    {
        var clock = new ManualClock();
        var compactions = 0;
        using var calls = new InFlightCalls(clock, () => compactions++);

        await calls.StartAsync(CancellationToken.None);
        clock.Advance(InFlightCalls.IdleDelay);
        clock.Advance(InFlightCalls.IdleDelay);

        Assert.AreEqual(1, compactions);
    }

    [TestMethod]
    public async Task Never_compacts_during_a_call()
    {
        var clock = new ManualClock();
        var compactions = 0;
        using var calls = new InFlightCalls(clock, () => compactions++);
        await calls.StartAsync(CancellationToken.None);

        calls.Enter();
        clock.Advance(InFlightCalls.IdleDelay * 3);
        Assert.AreEqual(0, compactions);

        calls.Exit();
        clock.Advance(InFlightCalls.IdleDelay - TimeSpan.FromSeconds(1));
        Assert.AreEqual(0, compactions);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.AreEqual(1, compactions);
    }

    [TestMethod]
    public async Task A_new_call_restarts_the_wait()
    {
        var clock = new ManualClock();
        var compactions = 0;
        using var calls = new InFlightCalls(clock, () => compactions++);
        await calls.StartAsync(CancellationToken.None);

        clock.Advance(InFlightCalls.IdleDelay - TimeSpan.FromSeconds(1));
        calls.Enter();
        calls.Exit();
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.AreEqual(0, compactions);

        clock.Advance(InFlightCalls.IdleDelay);
        Assert.AreEqual(1, compactions);
    }

    private sealed class ManualClock : TimeProvider
    {
        private readonly List<ManualTimer> _timers = [];
        private DateTimeOffset _now = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            _now += by;
            foreach (var timer in _timers.ToArray())
                timer.FireIfDue(_now);
        }

        private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
        {
            private DateTimeOffset? _due;

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                _due = dueTime == Timeout.InfiniteTimeSpan ? null : clock._now + dueTime;
                return true;
            }

            public void FireIfDue(DateTimeOffset now)
            {
                if (_due is not { } due || due > now)
                    return;

                _due = null;
                callback(state);
            }

            public void Dispose() => _due = null;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
