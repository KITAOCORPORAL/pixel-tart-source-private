using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Tasks;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class TaskCenterRecoveryOrderTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-13T10:00:00Z");
    private static TaskRuntimeState Item(int seconds, TaskLifecycleState state) => new()
    {
        Definition = new TaskDefinition(Guid.NewGuid(), null, "ExistingOperation", "任务" + seconds, "", null, Start),
        LastUpdatedAt = Start.AddSeconds(seconds), State = state
    };

    [TestMethod]
    public async Task ReopenCopyAfterScanAndMatch_OffersRetryForTheLatestCancelledItem()
    {
        var copy = Item(3, TaskLifecycleState.Cancelled);
        var engine = new History(copy, Item(2, TaskLifecycleState.Completed), Item(1, TaskLifecycleState.Completed));
        var center = new TaskCenterViewModel(engine);
        await center.InitializeAsync();
        Assert.HasCount(2, center.VisibleTasks);
        var first = center.VisibleTasks[0];
        Assert.AreEqual(copy.Definition.Id, first.Id);
        Assert.IsTrue(center.RetryCommand.CanExecute(first));
        await center.RetryCommand.ExecuteAsync(first);
        Assert.AreEqual(copy.Definition.Id, engine.Retried);
    }

    [TestMethod]
    public async Task LiveUpdateMovesExistingTaskToFrontAndStaleHistoryCannotUndoIt()
    {
        var old = Item(1, TaskLifecycleState.Completed);
        var engine = new History(Item(4, TaskLifecycleState.Running), Item(3, TaskLifecycleState.Completed), Item(2, TaskLifecycleState.Completed), old);
        var center = new TaskCenterViewModel(engine);
        await center.InitializeAsync();
        var previous = center.Tasks.Single(t => t.Id == old.Definition.Id);
        engine.Publish(old, TaskLifecycleState.PartiallyCompleted, Start.AddSeconds(5));
        await center.InitializeAsync();
        Assert.HasCount(3, center.VisibleTasks);
        Assert.AreEqual(TaskLifecycleState.Running, center.VisibleTasks[0].State);
        Assert.AreSame(previous, center.VisibleTasks[1]);
        Assert.AreEqual(TaskLifecycleState.PartiallyCompleted, previous.State);
        Assert.IsTrue(previous.CanRetry);
    }

    [TestMethod]
    public async Task ClearCompletedKeepsRecoverableWork()
    {
        var copy = Item(3, TaskLifecycleState.Cancelled);
        var center = new TaskCenterViewModel(new History(copy, Item(2, TaskLifecycleState.Completed), Item(1, TaskLifecycleState.Failed)));
        await center.InitializeAsync();
        center.ClearCompletedCommand.Execute(null);
        Assert.HasCount(2, center.VisibleTasks);
        Assert.IsTrue(center.VisibleTasks.All(x => x.CanRetry));
        Assert.IsFalse(center.ClearCompletedCommand.CanExecute(null));
    }

    [TestMethod]
    public void LiveSnapshotAtConstructionCanBeDisplayed()
    {
        var engine = new History();
        var task = Item(1, TaskLifecycleState.Cancelled);
        engine.Publish(task, task.State, task.LastUpdatedAt);
        var center = new TaskCenterViewModel(engine);
        Assert.IsTrue(center.VisibleTasks.Single().CanRetry);
    }

    [TestMethod]
    public async Task MoreMenuShowsEarlierRetryableTaskAndRestoresTwoCardDefault()
    {
        var copy = Item(1, TaskLifecycleState.Cancelled);
        var center = new TaskCenterViewModel(new History(Item(4, TaskLifecycleState.Running), Item(3, TaskLifecycleState.Completed), Item(2, TaskLifecycleState.Completed), copy));
        await center.InitializeAsync();
        Assert.HasCount(3, center.VisibleTasks);
        center.ShowTaskHistory = true;
        Assert.HasCount(4, center.VisibleTasks);
        var earlier = center.VisibleTasks.Single(t => t.Id == copy.Definition.Id);
        Assert.IsTrue(center.RetryCommand.CanExecute(earlier));
        center.ShowTaskHistory = false;
        Assert.HasCount(3, center.VisibleTasks);
        Assert.AreEqual(TaskLifecycleState.Running, center.VisibleTasks[0].State);
    }

    [TestMethod]
    [DataRow(0, TaskLifecycleState.Cancelled)]
    [DataRow(2, TaskLifecycleState.PartiallyCompleted)]
    public void CancellationDoesNotInventOneFailedPhoto(int finished, TaskLifecycleState state)
    {
        var snapshot = new TaskSnapshotViewModel(new(Guid.NewGuid(), null, "复制已匹配文件", state, 0, "文件操作", null,
            new TaskResultSummary(30, finished, 0, 0, 0, 0, 0, 0), null, null, "CancelledByUser", null, Start));
        Assert.DoesNotContain("处理失败", snapshot.FailedFileText);
        Assert.AreEqual("已取消", snapshot.FailureResult);
        Assert.IsTrue(snapshot.CanRetry);
        if (finished > 0) StringAssert.Contains(snapshot.OutputSafetyText, "2");
    }

    private sealed class History(params TaskRuntimeState[] rows) : ITaskEngine
    {
        public Guid Retried { get; private set; }
        public event EventHandler<TaskProgressSnapshot>? SnapshotChanged;
        public IReadOnlyList<TaskProgressSnapshot> Current { get; private set; } = [];
        public void Publish(TaskRuntimeState item, TaskLifecycleState state, DateTimeOffset time)
        {
            var snapshot = new TaskProgressSnapshot(item.Definition.Id, null, item.Definition.DisplayName, state,
                50, "", null, TaskResultSummary.Empty, null, null, null, null, time);
            Current = [snapshot];
            SnapshotChanged?.Invoke(this, snapshot);
        }
        public Task<IReadOnlyList<TaskRuntimeState>> LoadHistoryAsync(int limit = 200, CancellationToken token = default) =>
            Task.FromResult<IReadOnlyList<TaskRuntimeState>>(rows.Take(limit).ToArray());
        public Task RetryAsync(Guid id, CancellationToken token = default) { Retried = id; return Task.CompletedTask; }
        public Task<Guid> EnqueueAsync(TaskDefinition d, CancellationToken token = default) => throw new NotSupportedException();
        public Task WaitForCompletionAsync(Guid id, CancellationToken token = default) => throw new NotSupportedException();
        public Task PauseAsync(Guid id, CancellationToken token = default) => throw new NotSupportedException();
        public Task ResumeAsync(Guid id, CancellationToken token = default) => throw new NotSupportedException();
        public Task CancelAsync(Guid id, CancellationToken token = default) => throw new NotSupportedException();
        public Task ResolveAttentionAsync(Guid id, string action, CancellationToken token = default) => throw new NotSupportedException();
    }
}
