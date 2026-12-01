using System.IO;
using System.Net.Http;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Database;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Utilities;
using RAWSelectionAssistant.ViewModels;

internal static partial class Program
{
    private static async Task SeedProjectPhone()
    {
        if (Directory.EnumerateFileSystemEntries(Root).Any()) throw new InvalidOperationException("A fresh synthetic root is required.");
        var (_, service) = await Services();
        var projects = new SqliteProjectRepository(new PixelTartDatabase(AppDataPaths.DatabaseFile));
        var plans = new PlanningProjectStore(Path.Combine(AppDataPaths.DataDirectory, "ProjectPlanning"));
        var target = Guid.NewGuid();var decoy = Guid.NewGuid();var bookingId = Guid.NewGuid();
        foreach (var id in new[]{target, decoy})
        {
            await projects.UpsertAsync(new PhotoProjectRecord { Id = id, Name = "档期接续 · 同名项目" });
            await plans.SaveAsync(new PlanningProjectState(id, id==target ? bookingId : null) { Document = new PlanningDocument {
                Title = id==target ? "预约关联文档 B" : "对照文档 A", Body = id==target ? "合成测试 B" : "合成测试 A" } });
        }
        var start=new DateTimeOffset(DateTime.Now.Date.AddDays(1).AddHours(14));
        var saved=await service.SaveAsync(new ShootBookingDraft {Id=bookingId,ProjectId=target,CreateIfMissing=true,ExpectedRevision=0,
            MutationId=Guid.NewGuid().ToString(),Title="手机改期 · 测试预约 B",ClientDisplayName="合成客户",StartAt=start,EndAt=start.AddHours(1),
            TimeZoneId=TimeZoneInfo.Local.Id,ShootingType="Portrait",Status=ShootBookingStatus.Confirmed});
        Check(saved.Booking?.Revision==1 && saved.Booking.ProjectId==target,"isolated booking is linked to target project at v1");
        await File.WriteAllTextAsync(Path.Combine(Root,"identity.json"),System.Text.Json.JsonSerializer.Serialize(new{bookingId,target,decoy,
            targetDocument=(await plans.LoadAsync(target)).Document!.Package!.DocumentId,decoyDocument=(await plans.LoadAsync(decoy)).Document!.Package!.DocumentId,
            startAtUtc=start.ToUniversalTime(),endAtUtc=start.AddHours(1).ToUniversalTime()},Json));
        await File.WriteAllTextAsync(Path.Combine(Root,"schedule-owner.key"),Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
    }

    private static async Task ProjectIdentity()
    {
        if (Client.BaseAddress?.IsLoopback != true || !File.Exists(Path.Combine(Root, "seed-receipt.json")))
            throw new InvalidOperationException("Use a dedicated loopback server and a fresh synthetic seed root.");
        var (_, service) = await Services();
        var projects = new SqliteProjectRepository(new PixelTartDatabase(AppDataPaths.DatabaseFile));
        Check((await projects.ListAsync()).Count == 0, "isolated synthetic root contains no projects");
        var plans = new PlanningProjectStore(Path.Combine(AppDataPaths.DataDirectory, "ProjectPlanning"));
        var target = Guid.NewGuid();
        var decoy = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        foreach (var projectId in new[] { target, decoy })
        {
            await projects.UpsertAsync(new PhotoProjectRecord { Id = projectId, Name = "Synthetic paired project" });
            await plans.SaveAsync(new PlanningProjectState(projectId, projectId == target ? bookingId : null)
                { Document = new PlanningDocument { Title = "Existing synthetic plan" } });
        }
        var targetDocumentId = (await plans.LoadAsync(target)).Document!.Package!.DocumentId;
        var originalDecoy = await plans.LoadAsync(decoy);
        var start = DateTimeOffset.UtcNow.AddDays(9);
        var saved = await service.SaveAsync(new ShootBookingDraft { Id = bookingId, ProjectId = target, CreateIfMissing = true,
            ExpectedRevision = 0, MutationId = Guid.NewGuid().ToString(), Title = "Synthetic linked appointment", ClientDisplayName = "Fixture",
            StartAt = start, EndAt = start.AddHours(1), TimeZoneId = "UTC", ShootingType = "Portrait" });
        Check(saved.Booking?.Revision == 1, "linked booking created at revision one");
        using var calendar = new WorkCalendarViewModel(service, projects);
        calendar.SelectedSearchScope = calendar.SearchScopeOptions.Single(option => option.Value == BookingSearchScope.AllUnarchived);
        await calendar.InitializeAsync();
        await calendar.OpenBookingDetailsAsync(bookingId);
        Check(calendar.Details.Booking?.Revision == 1, "desktop detail was open before the mobile edit");
        var token = await Device("SYNTHETIC_DEVICE_URL.txt", "Synthetic project identity probe");
        var update = new { expectedRevision = 1, operationId = Guid.NewGuid().ToString(), startAtUtc = start.AddMinutes(15),
            endAtUtc = start.AddMinutes(75), status = "Confirmed" };
        var response = await Http(HttpMethod.Put, "/v1/schedule/bookings/" + bookingId, token, update);
        Check(response.GetProperty("receipt").GetProperty("revision").GetInt64() == 2, "schedule HTTP save advanced revision once");
        await ((AsyncRelayCommand)calendar.RefreshCommand).ExecuteAsync(null);
        Check(calendar.GlobalSearchResults.Single(row => row.Id == bookingId).StartAtUtc == update.startAtUtc, "global list displays mobile start time");
        Check(calendar.Details.Booking is { Revision: 2 } refreshed && refreshed.Id == bookingId && refreshed.ProjectId == target &&
            refreshed.StartAtUtc == update.startAtUtc && refreshed.EndAtUtc == update.endAtUtc, "open global-search detail displays the same booking, project, revision and times as the mobile save");
        var request = new TaskCompletionSource<PlanningNavigationRequestEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        calendar.PlanningRequested += (_, args) => request.TrySetResult(args);
        calendar.Details.FullPlanningCommand.Execute(null);
        var route = await request.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Check(route.ProjectId == target && route.BookingId == bookingId, "booking detail routes by both stored IDs");
        var planning = new PlanningCenterViewModel(projects, service, new WpfDialogService(null!), planning: plans);
        await planning.OpenProjectSafelyAsync(route.ProjectId, route.BookingId);
        Guid? reverse = null;
        planning.CalendarRequested += (_, id) => reverse = id;
        planning.OpenCalendarCommand.Execute(null);
        Check(!planning.IsOverview && planning.ProjectId == target && planning.PlanningDocumentId == targetDocumentId && reverse == bookingId,
            "existing project and document open and reverse route identifies original booking");
        var remainingDecoy = await plans.LoadAsync(decoy);
        Check(remainingDecoy.BookingId is null && remainingDecoy.Revision == originalDecoy.Revision &&
            remainingDecoy.Document!.Package!.DocumentId == originalDecoy.Document!.Package!.DocumentId, "same-named second project remains unchanged");
    }
}
