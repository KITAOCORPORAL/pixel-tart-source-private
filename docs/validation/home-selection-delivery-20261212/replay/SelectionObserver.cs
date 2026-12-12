using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

// A read-only startup hook in the ordinary EXE. No command invocations, input,
// frame forcing, application writes or file IO on the measured UI path.
internal static class SelectionObserver
{
    static object? Read(object? source, string prop) => source?.GetType().GetProperty(prop)?.GetValue(source);
    internal static void Start(string root)
    {
        if (Environment.GetEnvironmentVariable("SONY_FLOW_PHASE") is not ("selection" or "delivery") ||
            File.Exists(Path.Combine(root, "selection-events.json"))) return;
        var events = new List<object>();
        var seen = new HashSet<string>();
        var buttons = new Dictionary<string, Button>();
        var clock = Stopwatch.Frequency;
        var file = Path.Combine(root, "selection-events.json");
        var started = false;
        bool done = false;
        void Stamp(string key, string? text = null)
        {
            var tick = Stopwatch.GetTimestamp();
            if (done || !seen.Add(key)) return;
            events.Add(new {key, tick, text});
        }
        void Finish()
        {
            if (done || !started) return;
            done = true;
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new {pid = Environment.ProcessId, clock, events}));
            File.Move(file + ".tmp", file);
        }
        bool Available(string id) => buttons.TryGetValue(id, out var b) && b.IsVisible && b.IsEnabled &&
            b.IsHitTestVisible && b.ActualWidth > 0 && b.ActualHeight > 0 && b.IsLoaded;
        void LocateButtons(DependencyObject parent)
        {
            if (buttons.Count == 3) return;
            if (parent is Button b)
            {
                var id = AutomationProperties.GetAutomationId(b);
                if (id is ("OnlineUploadProxies" or "OnlinePublish" or "OnlineCopyLink") && buttons.TryAdd(id, b))
                {
                    b.IsVisibleChanged += (_, _) => CheckActions();
                    b.IsEnabledChanged += (_, _) => CheckActions();
                    b.Loaded += (_, _) => CheckActions();
                }
            }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent) && buttons.Count < 3; i++)
                LocateButtons(VisualTreeHelper.GetChild(parent, i));
        }
        void CheckActions()
        {
            if (!started || done || !seen.Contains("previewsReady")) return;
            if (buttons.Count < 3) LocateButtons(Application.Current.MainWindow);
            if (!seen.Contains("uploadClick") && Available("OnlineUploadProxies")) Stamp("uploadEnabled");
            if (seen.Contains("cloudReady") && Available("OnlinePublish")) Stamp("publishEnabled");
            if (seen.Contains("publishClick") && Available("OnlineCopyLink"))
            {
                Stamp("linkReady");
                Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, Finish);
            }
        }
        void ObservePreparation(Button send)
        {
            var vm = Application.Current.MainWindow.DataContext;
            var album = Read(Read(vm, "OnlineSelectionPage"), "ProjectPage");
            int rendered = 0;
            if (send.DataContext is INotifyPropertyChanged workspace)
                workspace.PropertyChanged += (_, e) => {
                    if (!done && e.PropertyName == "ExportStatus") Stamp("render" + ++rendered, Read(workspace, "ExportStatus")?.ToString());
                };
            if (album is INotifyPropertyChanged project)
                project.PropertyChanged += (_, e) => {
                    if (done) return;
                    if (e.PropertyName == "Project") Stamp("albumCreated");
                    if (e.PropertyName == "StatusText" && Read(album, "ReadyCount") is 2) Stamp("importReady");
                    if (seen.Contains("uploadClick") && Read(album, "CloudConfirmedCount") is 2) Stamp("cloudReady");
                    CheckActions();
                };
            if (Read(album, "Assets") is INotifyCollectionChanged assets)
                assets.CollectionChanged += (_, e) => {
                    if (done || e.NewItems is null) return;
                    foreach (INotifyPropertyChanged item in e.NewItems)
                    {
                        Stamp("add" + (e.NewStartingIndex + 1));
                        item.PropertyChanged += (_, _) => {
                            if (done || seen.Contains("previewsReady")) return;
                            if (Read(item, "ProxyJpegPath") is string path && path.Length > 0)
                            {
                                if (Read(album, "ReadyCount") is 2) Stamp("previewsReady");
                                else Stamp("firstProxy");
                            }
                        };
                    }
                };
            send.IsEnabledChanged += (_, _) => {
                if (send.IsEnabled || seen.Contains("disabled")) return;
                Stamp("disabled");
                // Loaded is below Render. Record the first dispatcher turn after
                // WPF can lay out/paint the disabled control, not monitor latency.
                send.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => {
                    if (send.IsVisible && !send.IsEnabled) Stamp("feedback");
                });
            };
            Application.Current.MainWindow.LayoutUpdated += (_, _) => CheckActions();
        }
        EventManager.RegisterClassHandler(typeof(Button), ButtonBase.ClickEvent, new RoutedEventHandler((sender, _) => {
            var button = (Button)sender;
            switch (AutomationProperties.GetAutomationId(button))
            {
                case "PhotoSendOnlineSelection" when !started:
                    started = true;
                    Stamp("click");
                    ObservePreparation(button);
                    break;
                case "OnlineUploadProxies" when started: Stamp("uploadClick"); break;
                case "OnlinePublish" when started: Stamp("publishClick"); break;
            }
        }), true);
        Application.Current.Exit += (_, _) => Finish();
    }
}
