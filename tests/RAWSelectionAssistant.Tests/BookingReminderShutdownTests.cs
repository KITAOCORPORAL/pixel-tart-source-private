using System.Reflection;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Core.Services.Bookings;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class BookingReminderShutdownTests
{
    [TestMethod]
    public async Task StopAndConcurrentDisposeWaitForInFlightQueryBeforeReleasingGate()
    {
        var fixture = new Fixture();
        var scheduler = fixture.Scheduler;
        var work = scheduler.ProcessMissedAsync();
        await fixture.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var stop = scheduler.StopAsync();
        var first = scheduler.DisposeAsync().AsTask();
        var second = scheduler.DisposeAsync().AsTask();
        try
        {
            Assert.IsFalse(stop.IsCompleted, "Stop must wait for actual query completion.");
            Assert.IsFalse(first.IsCompleted);
            Assert.AreSame(first, second, "Concurrent disposal must share the drain.");
            await scheduler.CheckDueAsync(); // A queued callback must not re-enter.
            Assert.AreEqual(1, fixture.Calls);
        }
        finally { fixture.Release.TrySetResult([]); }
        await Task.WhenAll(work, stop, first, second).WaitAsync(TimeSpan.FromSeconds(3));
        await scheduler.CheckDueAsync();
        await scheduler.DisposeAsync();
        Assert.AreEqual(1, fixture.Calls);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => scheduler.StartAsync());
    }

    [TestMethod]
    public async Task CancelledStopWaitDoesNotDisposeGateBeforeWorkerFinishes()
    {
        var fixture = new Fixture();
        var work = fixture.Scheduler.ProcessMissedAsync();
        await fixture.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        using var cancellation = new CancellationTokenSource();
        var waiting = fixture.Scheduler.StopAsync(cancellation.Token);
        cancellation.Cancel();
        try
        {
            await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => waiting);
            Assert.IsFalse(work.IsCompleted);
            Assert.IsFalse(fixture.Scheduler.StopAsync().IsCompleted);
        }
        finally { fixture.Release.TrySetResult([]); }
        await work;
        await fixture.Scheduler.DisposeAsync();
    }

    [TestMethod]
    public async Task StopDuringStartupCannotInstallLateTimerAndAllowsExplicitRestart()
    {
        var fixture = new Fixture();
        var start = fixture.Scheduler.StartAsync();
        await fixture.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var stop = fixture.Scheduler.StopAsync();
        try { Assert.IsFalse(stop.IsCompleted); }
        finally { fixture.Release.TrySetResult([]); }
        await Task.WhenAll(start, stop);
        Assert.IsFalse(fixture.Scheduler.IsRunning, "A completed startup query cannot restart a stopped timer.");
        await fixture.Scheduler.CheckDueAsync();
        Assert.AreEqual(1, fixture.Calls);
        await fixture.Scheduler.StartAsync();
        Assert.IsTrue(fixture.Scheduler.IsRunning);
        Assert.AreEqual(2, fixture.Calls);
        await fixture.Scheduler.DisposeAsync();
        Assert.IsFalse(fixture.Scheduler.IsRunning);
    }

    private sealed class Fixture
    {
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<IReadOnlyList<ReminderDefinition>> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls;
        public BookingReminderScheduler Scheduler { get; }
        public Fixture()
        {
            var repository = ReminderProxy.Create<IReminderRepository>((method, _) =>
            {
                if (method.Name != nameof(IReminderRepository.ListDueActiveAsync)) throw new NotSupportedException(method.Name);
                Interlocked.Increment(ref Calls);
                Entered.TrySetResult();
                return Release.Task;
            });
            Scheduler = new(repository, null!, null!, null!);
        }
    }

    public class ReminderProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Handler = null!;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Handler(method!, args);
        public static T Create<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class
        {
            var proxy = Create<T, ReminderProxy>();
            ((ReminderProxy)(object)proxy).Handler = handler;
            return proxy;
        }
    }
}
