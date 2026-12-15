using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

internal static class Stress
{
    [STAThread] static int Main(string[] args) => Driver.StressPass(args);
}

// Link the ordinary 1209 photo controls and the 1211 directed gestures, without
// running either historic entry point. Every run owns a new disposable QA root.
internal static partial class Driver
{
    private const int UoiIo = 6;

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetUserObjectInformationW")]
    private static extern bool GetDesktopInputState(nint desktopHandle, int index, out int receivesInput, int size, out int needed);

    static string Digest(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
    public static int StressPass(string[] args)
    {
        if (args.Length != 4) return 2;
        root=Path.GetFullPath(args[0]); executable=Path.GetFullPath(args[1]); work=P("project.ptstudio.json");
        string stage=args[3];
#if GESTURE
        if (stage!="exposure") return 2;
#else
        if (stage is not ("fresh" or "switch" or "burst" or "clicks" or "keys" or "arrows" or "arrows-paced" or "verify1" or "verify2")) return 2;
#endif
        desktop=GetThreadDesktop(GetCurrentThreadId());
        var name = DesktopName(desktop);
        var allowed = name.StartsWith("KitaoQA_", StringComparison.Ordinal)
            && name == Environment.GetEnvironmentVariable("KITAO_QA_CREATED_DESKTOP")
            && GetDesktopInputState(desktop, UoiIo, out var receivesInput, sizeof(int), out _)
            && receivesInput == 0;
        if (!allowed || !File.Exists(P("isolated-test.json")) || File.Exists(P(stage+"-launch.json"))) return 4;
        var start=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!};
        foreach(var k in start.Environment.Keys.Where(k=>k.StartsWith("PIXELTART_")||k.StartsWith("PIXEL_TART_")||k.StartsWith("SONY_")||k.StartsWith("KITAO_")).ToArray())start.Environment.Remove(k);
        start.Environment["PIXEL_TART_ISOLATED_RUNTIME"]="1"; start.Environment["PIXEL_TART_ISOLATED_RUNTIME_ROOT"]=P("runtime");
        start.Environment["LOCALAPPDATA"]=P("runtime-local");start.Environment["TMP"]=start.Environment["TEMP"]=P("runtime-temp");
        start.Environment["DOTNET_STARTUP_HOOKS"]=Path.GetFullPath(args[2]);
#if GESTURE
        start.Environment["KITAO_EXPOSURE_OBSERVATION"]=root;
#else
        start.Environment["KITAO_SPLIT_OBSERVATION"]=root;
        if(stage is "burst" or "clicks" or "keys" or "arrows" or "arrows-paced")
        {
            var observation = stage == "arrows-paced" ? P("arrows-paced-observation") : root;
            Directory.CreateDirectory(observation);
            start.Environment["KITAO_EXPOSURE_OBSERVATION"]=observation;
            start.Environment["DOTNET_STARTUP_HOOKS"]+=Path.PathSeparator+P("tools/Gesture/observer/ExposureObserver.dll");
        }
#endif
        if (stage!="fresh")
        {
            using var current=JsonDocument.Parse(File.ReadAllBytes(work));
            start.ArgumentList.Add("--workflow-project="+ current.RootElement.GetProperty("workflowProjectId").GetGuid());
            start.ArgumentList.Add("--studio-resume="+work);
        }
        var clock=Stopwatch.StartNew();app=Process.Start(start)!;
        var guard=new Thread(()=>Guard(stage,app)) { IsBackground=true };guard.Start();
        Write(stage+"-launch.json",new {app.Id,creationUtc=app.StartTime.ToUniversalTime(),version=FileVersionInfo.GetVersionInfo(executable).ProductVersion,sha256=Digest(executable)});
        try
        {
            Mark(stage);
#if GESTURE
            Run(6);
#else
            if(stage=="fresh") {StartFresh(); if(!File.Exists(P("stars-B.json"))) throw new IOException("Missing star checkpoint");}
            else Inspect(stage);
#endif
            var closing=clock.Elapsed.TotalMilliseconds;
            Click("关闭窗口");
            if(!app.WaitForExit(22000) || app.ExitCode!=0)throw new IOException("Normal close failed");
            guard.Join();
            Write(stage+"-finish.json",new {closeIncludingControlLookupMs=clock.Elapsed.TotalMilliseconds-closing,totalMs=clock.Elapsed.TotalMilliseconds,originalHashes=new[]{Digest(P("sources/A/FRAME.ARW")),Digest(P("sources/B/FRAME.ARW"))}});
            return 0;
        }
        catch(Exception ex)
        {
            Log(ex.ToString());
#if !GESTURE
            try {Inventory(stage+"-failure.private.json");}catch{ }
#endif
            if(!app.HasExited){app.CloseMainWindow();app.WaitForExit(5000);}
            if(app.HasExited)guard.Join();else Log("Retained isolated QA process for inspection");
            return 1;
        }
    }
#if !GESTURE
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool ScreenToClient(nint window,ref System.Drawing.Point p);
    static Action[] DirectedArrows(AutomationElement strip,int indexA)
    {
        var window=Windows().Single(h=>AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty,"Filmstrip"))!=null);
        var thread=GetWindowThreadProcessId(window,out var pid);
        if(pid!=app.Id || GetThreadDesktop(thread)!=desktop)throw new IOException("Unowned window");
        if(!AttachThreadInput(GetCurrentThreadId(),thread,true))throw new IOException("No private input queue");
        try
        {
            SetForegroundWindow(window);SetFocus(window);
            var items=strip.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>().ToArray();
            if(items.Length!=2)throw new IOException("Expected two cards in photo workspace");
            items[1-indexA].SetFocus();
        }
        finally {AttachThreadInput(GetCurrentThreadId(),thread,false);}
        Action Key(int key)=>()=>{
            if(GetWindowThreadProcessId(window,out var p)!=thread || p!=app.Id || GetThreadDesktop(thread)!=desktop)throw new IOException("Window lost");
            var data=(nint)((MapVirtualKey((uint)key,0)<<16)|0x01000001u);
            if(!PostMessage(window,0x100,key,data))throw new IOException("Key down");
            Thread.Sleep(40);
            if(!PostMessage(window,0x101,key,data|unchecked((nint)(int)0xc0000000)))throw new IOException("Key up");
        };
        return new[]{Key(indexA==1?39:37),Key(indexA==1?37:39)};
    }
    static Action DirectedClick(AutomationElement button,bool keyboard)
    {
        var window=Windows().Single(h=>AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty,"PhotoStrip"))!=null);
        var thread=GetWindowThreadProcessId(window,out var pid);
        if(pid!=app.Id || GetThreadDesktop(thread)!=desktop)throw new IOException("Unowned window");
        var box=button.Current.BoundingRectangle;
        var pt=new System.Drawing.Point((int)(box.Left+box.Width/2),(int)(box.Top+box.Height/2));
        if(!ScreenToClient(window,ref pt)||pt.X<0||pt.Y<0)throw new IOException("Unreachable card");
        var pos=(nint)(pt.X | pt.Y<<16);
        void Post(uint code,int buttons)
        {
            if(GetWindowThreadProcessId(window,out var p)!=thread || p!=app.Id || GetThreadDesktop(thread)!=desktop || !PostMessage(window,code,buttons,pos))
                throw new IOException("Private input failed");
        }
        return ()=>{
            if(!AttachThreadInput(GetCurrentThreadId(),thread,true))throw new IOException("Unattached private input queue");
            var old=new byte[256];bool restore=false;
            try
            {
                SetForegroundWindow(window);SetFocus(window);
                if(keyboard)
                {
                    button.SetFocus();
                    if(!button.Current.HasKeyboardFocus)throw new IOException("Filmstrip button cannot receive private keys");
                    var param=(nint)((MapVirtualKey(13,0)<<16)|1u);
                    if(!PostMessage(window,0x100,13,param))throw new IOException("Private key down failed");
                    Thread.Sleep(30);
                    if(!PostMessage(window,0x101,13,param|unchecked((nint)(int)0xc0000000)))throw new IOException("Private key up failed");
                    return;
                }
                if(!GetKeyboardState(old))throw new IOException("Button state missing");
                restore=true;var pressed=(byte[])old.Clone();pressed[1]=0x80;
                Post(0x200,0);Thread.Sleep(16);
                if(!SetKeyboardState(pressed))throw new IOException("Button not held");
                Post(0x201,1);Thread.Sleep(27);Post(0x202,0);Thread.Sleep(14);
            }
            finally {if(restore)SetKeyboardState(old);AttachThreadInput(GetCurrentThreadId(),thread,false);}
        };
    }
    static bool IsPortraitPair => Environment.GetEnvironmentVariable("GUANGJING_TEST_SONY_PORTRAIT_PAIR") == "1";
    static (int Width, int Height) ExpectedDrawing(string role) => (IsPortraitPair, role) switch
    {
        (true, "A") => (1600, 1067),
        (true, "B") => (1067, 1600),
        (false, "A") => (1600, 1075),
        (false, "B") => (1600, 1067),
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };
    static JsonElement WaitForPacedDrawing(long keyTime, string role)
    {
        JsonElement matched = default;
        var log = P("arrows-paced-observation/drawing.jsonl");
        Until(() =>
        {
            if (!File.Exists(log)) return false;
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is string line)
            {
                if (!line.EndsWith('}')) break;
                using var row = JsonDocument.Parse(line);
                var evt = row.RootElement;
                if (evt.GetProperty("kind").GetString() != "draw" || evt.GetProperty("ticks").GetInt64() < keyTime) continue;
                var data = evt.GetProperty("data");
                if (Path.GetFileName(Path.GetDirectoryName(data.GetProperty("target").GetString())) != role) continue;
                if ((data.GetProperty("width").GetInt32(), data.GetProperty("height").GetInt32()) != ExpectedDrawing(role))
                    continue;
                matched = evt.Clone();
                return true;
            }
            return false;
        }, $"expected drawing of {role} after one directed key", 20);
        return matched;
    }

    static void Inspect(string stage)
    {
        DeliveryWaitDarkroom();
        var before=Doc(work);
        bool Ratings(JsonElement doc)=>UpperPhoto(doc,"A").GetProperty("sessionRating").GetInt32()==4 && UpperPhoto(doc,"B").GetProperty("sessionRating").GetInt32()==5;
        if(!Ratings(before))throw new InvalidDataException("Star ratings changed");
        var b=UpperPhoto(before,"B");var identity=b.GetProperty("id").GetGuid();
        if(before.GetProperty("activeTargetId").GetGuid()!=identity)throw new InvalidDataException("Wrong active image after restart");
        var first=ObservePhoto(stage+"-b","B");
        if(stage is "switch" or "burst" or "clicks" or "keys" or "arrows" or "arrows-paced")
        {
            Mark("rating filter");
            var rating=Find(e=>Name(e,"评分筛选")&&e.Current.ControlType==ControlType.Slider&&!e.Current.IsOffscreen && e.Current.BoundingRectangle.Width>0);
            if(rating!=null)
            {
                var range=(RangeValuePattern)rating.GetCurrentPattern(RangeValuePattern.Pattern);
                try
                {
                    range.SetValue(5); Until(()=>UpperCards().Length==1,"Five-star filter");
                    OpenUpperPhoto(UpperCards()[0]); ObservePhoto("only-five","B");
                    range.SetValue(0); Until(()=>UpperCards().Length==2,"Rating clear");
                    Write("filter.json",new {visible=true,onlyFive="B",count=1,cleared=2});
                }
                finally { if(range.Current.Value!=0)range.SetValue(0); }
            }
            else Write("filter.json",new {visible=false});
            var cards=new[]{UpperCard("A"),UpperCard("B")};
            Action Locate(AutomationElement card)
            {
                var hit=card.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button)).Cast<AutomationElement>()
                    .Where(x=>!x.Current.IsOffscreen && x.Current.ProcessId==app.Id && x.Current.BoundingRectangle.Height>35 && x.Current.BoundingRectangle.Width>60)
                    .OrderByDescending(x=>x.Current.BoundingRectangle.Width*x.Current.BoundingRectangle.Height).First();
                return stage is "clicks" or "keys" or "arrows" ? DirectedClick(hit,stage=="keys") : ((InvokePattern)hit.GetCurrentPattern(InvokePattern.Pattern)).Invoke;
            }
            var indexA=Array.FindIndex(before.GetProperty("targets").EnumerateArray().ToArray(),item=>item.GetProperty("id").GetGuid()==UpperPhoto(before,"A").GetProperty("id").GetGuid());
            var actions=(stage is "arrows" or "arrows-paced")?DirectedArrows(VisibleName("Filmstrip",ControlType.List),indexA):stage=="switch"?null:cards.Select(Locate).ToArray();
            Mark(stage+" filmstrip");var elapsed=Stopwatch.StartNew();var times=new List<double>();var ticks=new List<long>();
            bool paced = stage == "arrows-paced";
            var acknowledgements = new List<double>();
            var observedColors = new Dictionary<string, string>();
            for(int i=0;i<32;i++)
            {
                var t=Stopwatch.GetTimestamp(); ticks.Add(t); if(actions==null)OpenUpperPhoto(cards[i%2]);else actions[i%2].Invoke();
                times.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);Thread.Sleep(65);
                if (paced)
                {
                    var role = i % 2 == 0 ? "A" : "B";
                    var frame = WaitForPacedDrawing(t, role);
                    var data = frame.GetProperty("data");
                    var rgb = data.GetProperty("rgb").GetRawText();
                    if (!observedColors.TryAdd(role, rgb) && observedColors[role] != rgb)
                        throw new InvalidDataException($"Observed pixels changed for {role}");
                    if (observedColors.Count == 2 && observedColors["A"] == observedColors["B"])
                        throw new InvalidDataException("Observed pixels do not distinguish A and B");
                    acknowledgements.Add(Stopwatch.GetElapsedTime(t, frame.GetProperty("ticks").GetInt64()).TotalMilliseconds);
                }
                if(i==14 && stage is ("clicks" or "keys" or "arrows" or "arrows-paced"))
                {
                    var mid=ObservePhoto("mid-a","A");
                    if(mid.GetProperty("viewSourceSize")[0].GetInt32()!=(IsPortraitPair ? 7028 : 3880))throw new InvalidDataException("Midpoint is not A");
                }
            }
            var posted=elapsed.Elapsed.TotalMilliseconds;
            if(stage is "burst" or "clicks" or "keys" or "arrows" or "arrows-paced") Thread.Sleep(1500);
            var end=ObservePhoto("last-b","B"); Thread.Sleep(1400);var late=ObservePhoto("late-b","B");
            bool EqualFrame(JsonElement left,JsonElement right)=>new[]{"rgb","originalSize","viewSourceSize"}.All(p=>left.GetProperty(p).GetRawText()==right.GetProperty(p).GetRawText());
            var same=EqualFrame(first,end)&&EqualFrame(end,late);
            Write(stage+".json", new {switches=times.Count,lookupAndInvokeMs=times,postedMs=posted,firstTick=ticks.First(),lastTick=ticks.Last(),ticks,withLateProbeMs=elapsed.Elapsed.TotalMilliseconds,sameLastFrame=same,firstSize=first.GetProperty("originalSize"),lastSize=late.GetProperty("originalSize")});
            if(!same)throw new InvalidDataException("A late or different frame replaced B");
            if (paced) Write("arrows-paced-timing.json", new { acknowledgementsMs = acknowledgements, stableDistinctRolePixels = true });
        }
        var expected=stage is "switch" or "burst" or "clicks" or "keys" or "arrows" or "arrows-paced"?0:Doc(P("saved.json")).GetProperty("finalValue").GetDouble();
        UpperSave(stage+"-persisted",doc=>Ratings(doc)&&doc.GetProperty("activeTargetId").GetGuid()==identity&&
            Math.Abs(DeliveryExposure(ActiveVersion(UpperPhoto(doc,"B")))-expected)<1e-8 &&
            Math.Abs(DeliveryExposure(ActiveVersion(UpperPhoto(doc,"A"))))<1e-8);
        Write(stage+"-checked.json",new {starsA=4,starsB=5,active="B",EV_A=0,EV_B=expected,version=ActiveVersion(b).GetProperty("id").GetGuid(),size=first.GetProperty("viewSourceSize")});
    }
#endif
}
