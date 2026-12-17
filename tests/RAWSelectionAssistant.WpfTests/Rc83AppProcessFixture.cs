using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace RAWSelectionAssistant.WpfTests;

// A WPF Application is process-scoped. Re-run the exact original methods in distinct
// testhosts, retaining one explicit workspace for each ordered acceptance scenario.
internal static class Rc83AppProcessFixture
{
    private static readonly string RunId=Guid.NewGuid().ToString("N");
    private static readonly SemaphoreSlim Gate=new(1,1);
    private static readonly Dictionary<string,HashSet<string>> Passed=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,string> Failed=new(StringComparer.Ordinal);
    private sealed record Scenario(string Name,string OutputKey,string[] Methods);
    private static readonly Scenario[] Scenarios=
    [
        new("recovery","KITAO_WORKSPACE_RECOVERY_ROOT",[nameof(WorkspaceSaveRecoveryTests.FailedSwitchRepairsSavesThenSwitchesBackWithoutPoisonedDispose),nameof(WorkspaceSaveRecoveryTests.IndependentProcessReopensRecoveredCanvasAndBothLibraryLeases)]),
        new("snapshot","KITAO_PLANNING_CANVAS_ROOT",[nameof(PlanningCanvasConsistencyTests.CreateIndependentReopenFixture),nameof(PlanningCanvasConsistencyTests.IndependentReopenPreservesPngWithoutReadingOfflineCanvasSources)]),
        new("lighttable","KITAO_LIGHTTABLE_ROOT",[nameof(LightTableWorkflowTests.PinArrangeFilmCancelAndSaveActualProject),nameof(LightTableWorkflowTests.IndependentViewingTableAndFilmReopen)]),
        new("company","KITAO_COMPANY_WORKFLOW_ROOT",["CompleteAppCreateMixedCanvasSaveAndInsertFixedSnapshot","IndependentCompleteAppReopenEditAndManuallyUpdateSnapshot","ThirdCompleteAppReopenKeepsBothSnapshotIdentitiesAndLayerStates","BusyLibraryReportsInlineAndPreservesCurrentCanvas","LinkedBookingContinuePlanningClosesSavedOverlayAndKeepsProjectIdentity"]),
        new("favorite","KITAO_FAVORITES_ACCEPTANCE_ROOT",["Phase1FavoriteViaVisibleMaterialShelf","Phase2RestartFilterFavoriteAddAndSave","Phase3ReopenProjectExportAlphaAndUnfavorite"]),
        new("usage","KITAO_FAVORITES_ACCEPTANCE_ROOT",["UsedPhase1AddRemoveMultiplicityUndoRedoAndSave","UsedPhase2RestartSwitchCanvasAndUnfavoriteKeepsUsage","UsedPhase3SwitchLibraryRestoreOriginalAndExport"]),
        new("http","KITAO_FAVORITES_ACCEPTANCE_ROOT",["HttpPhase1OfflineDraftAndProxyPersist","HttpPhase2RestartUploadPublishAndCopyLink","HttpConvergedRejectsWrongProjectReceiptOverHttp","HttpPhase3RefreshConfirmedResultAndSyncWorkflow","HttpConvergedReopenReturnsToSameWorkflow","HttpPhase4ReopenPersistsConfirmedResultAndRevoke"]),
        new("hosted","KITAO_PLANNING_CANVAS_ROOT",["CompleteHostActualCaptureButtonAndFreeCanvasLayout"])
    ];
    public static async Task RunPair<T>(string method, Func<Task> original)
    {
        if (!await RunIfParent<T>(method)) await original();
    }

    public static async Task<bool> RunIfParent<T>(string method)
    {
        var identity=typeof(T).FullName+"."+method;
        if(Environment.GetEnvironmentVariable("KITAO_RC82_HEAVY_CHILD")==identity)return false;
        var scenario=Scenarios.Single(s=>s.Methods.Contains(method,StringComparer.Ordinal));
        var runtime=Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME_ROOT")??throw new InvalidOperationException("Explicit App test runtime required.");
        if(Environment.GetEnvironmentVariable("PIXEL_TART_ISOLATED_RUNTIME")!="1")throw new InvalidOperationException("App validation requires isolation.");
        var root=Path.Combine(Path.GetFullPath(runtime),"app-scenarios",RunId,scenario.Name);
        var outputs=Directory.CreateDirectory(Path.Combine(root,"outputs")).FullName;
        var environment=new Dictionary<string,string>{{scenario.OutputKey,outputs}};
        await Gate.WaitAsync();
        try
        {
            // Success is cached only in this parent invocation and this exact isolated
            // scenario root. A prior TRX, receipt file, or failed attempt cannot seed it.
            if(!Passed.TryGetValue(root,out var successful))Passed[root]=successful=new(StringComparer.Ordinal);
            foreach(var prerequisite in Prerequisites(scenario.Name,method).Append(method))
            {
                if(successful.Contains(prerequisite))continue;
                if(Failed.TryGetValue(root+":"+prerequisite,out var previous))Assert.Fail("Required original method already failed in this scenario: "+prerequisite+". Retained evidence: "+previous);
                try{Assert.IsTrue(await Rc82RawProcessFixture.RunIfParent<T>(prerequisite,root,environment),"Parent must create an independent original-method process.");}
                catch(Exception error){Failed[root+":"+prerequisite]=error.Message;throw;}
                successful.Add(prerequisite);
                await File.WriteAllTextAsync(Path.Combine(root,"scenario.json"),JsonSerializer.Serialize(new{runId=RunId,scenario=scenario.Name,parentPid=Environment.ProcessId,assemblySha256=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(typeof(T).Assembly.Location))),passed=successful.ToArray(),originalAssertions=true,sharedWorkspace=true}));
            }
            return true;
        }
        finally{Gate.Release();}
    }
    private static string[] Prerequisites(string scenario,string method)=>scenario switch
    {
        "company"=>method switch
        {
            "IndependentCompleteAppReopenEditAndManuallyUpdateSnapshot"=>["CompleteAppCreateMixedCanvasSaveAndInsertFixedSnapshot"],
            "ThirdCompleteAppReopenKeepsBothSnapshotIdentitiesAndLayerStates"=>["CompleteAppCreateMixedCanvasSaveAndInsertFixedSnapshot","IndependentCompleteAppReopenEditAndManuallyUpdateSnapshot"],
            "BusyLibraryReportsInlineAndPreservesCurrentCanvas"=>["CompleteAppCreateMixedCanvasSaveAndInsertFixedSnapshot"],
            _=>[]
        },
        "favorite" or "usage" or "recovery" or "snapshot" or "lighttable"=>Scenarios.Single(s=>s.Name==scenario).Methods.Take(Array.IndexOf(Scenarios.Single(s=>s.Name==scenario).Methods,method)).ToArray(),
        // These are actual service-dependent phases. Preserve their original offline,
        // publication, wrong-receipt and confirmed-receipt requirements; never inject
        // a mock response to make a precondition pass.
        "http"=>Scenarios.Single(s=>s.Name==scenario).Methods.Take(Array.IndexOf(Scenarios.Single(s=>s.Name==scenario).Methods,method)).ToArray(),
        _=>[]
    };
}
