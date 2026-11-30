using System.Windows;
using System.Windows.Controls;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Views;
using static RAWSelectionAssistant.WpfTests.RuntimeCorrectionWpfTests;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class PlanningProjectListWpfTests
{
    [TestMethod]
    public Task SameRowReopensFromOverviewAndFailedSaveKeepsCurrentPlan() => RunSta(async () =>
    {
        EnsureTestApplication();
        using var fixture = await PlanningFoundationWpfTests.Fixture.Create();
        const string title = "秋冬服装型录";
        await fixture.Planning.UpdateDocumentAsync(fixture.Id, new() { Title = title, Subtitle = "首轮样例" }, new());
        var otherId = Guid.NewGuid();
        await fixture.Projects.UpsertAsync(new PhotoProjectRecord { Id = otherId, Name = title });
        await fixture.Planning.UpdateDocumentAsync(otherId, new() { Title = title, Subtitle = "同名对照" }, new());

        var vm = fixture.Vm;
        var view = new PlanningCenterView { DataContext = vm, Width = 1600, Height = 768 };
        view.Measure(new Size(1600, 768));
        view.Arrange(new Rect(0, 0, 1600, 768));
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        var list = (ListBox)view.FindName("DocumentList");
        var body = (Panel)view.FindName("DocumentContent");

        try
        {
            await vm.EnterWorkspaceAsync();
            Assert.IsTrue(vm.IsOverview);
            await SelectProjectAsync(fixture.Id);
            Assert.AreEqual("首轮样例", vm.DocumentSubtitle);

            await vm.ShowOverviewAsync();
            Assert.IsTrue(vm.IsOverview);
            Assert.AreEqual(fixture.Id, vm.ProjectId);
            Assert.IsNull(list.SelectedItem, "Returning to the overview must let the previous row trigger opening again.");

            await SelectProjectAsync(fixture.Id);
            Assert.AreEqual("首轮样例", vm.DocumentSubtitle);
            await vm.SelectContentSafelyAsync("镜头清单");
            Assert.IsTrue(body.Children.OfType<DataGrid>().Any(), "The reopened project has an editable shot table.");

            await vm.NewShotCommand.ExecuteAsync(null);
            var shotId = vm.SelectedShot!.ShotId;
            vm.StageShot(vm.ShotDraft(shotId) with { Name = "" });
            list.SelectedItem = vm.PlanningProjects.Single(p => p.ProjectId == otherId);
            await WaitForListAsync();
            Assert.AreEqual(fixture.Id, vm.ProjectId, "The invalid shot draft must block switching projects.");
            Assert.AreEqual(fixture.Id, ((PlanningProjectCard)list.SelectedItem).ProjectId);

            vm.StageShot(vm.ShotDraft(shotId) with { Name = "细节 · 衣领纹理" });
            Assert.IsTrue(await vm.FlushAsync());
            await SelectProjectAsync(otherId);
            Assert.AreEqual("同名对照", vm.DocumentSubtitle);
        }
        finally
        {
            view.DataContext = null;
        }

        async Task WaitForListAsync()
        {
            for (var attempt = 0; attempt < 300 && (!list.IsEnabled || vm.IsPlanningLoading); attempt++)
                await Task.Delay(20);
            Assert.IsTrue(list.IsEnabled && !vm.IsPlanningLoading, "The project list did not finish loading.");
        }

        async Task SelectProjectAsync(Guid projectId)
        {
            list.SelectedItem = vm.PlanningProjects.Single(p => p.ProjectId == projectId);
            await WaitForListAsync();
            Assert.AreEqual(projectId, vm.ProjectId);
            Assert.IsFalse(vm.IsOverview);
        }
    });
}



