        // Independent channel. Observe the actual retained photo visual at the WPF
        // render callback, without requesting layout or marking the image dirty.
        WeakReference<BitmapSource>? priorRender = null;
        var renderLog = new StreamWriter(Path.Combine(directory, "render-observed.jsonl")) { AutoFlush = true };
        void OnRendering(object? sender, EventArgs args)
        {
            try
            {
                if (view is not { IsVisible:true } || slider is not { IsVisible:true }) return;
                if (FindImage(VisualTreeHelper.GetDrawing(view)) is not { ImageSource: BitmapSource image }) return;
                if (priorRender is not null && priorRender.TryGetTarget(out var prior) && ReferenceEquals(image, prior)) return;
                var ticks = Stopwatch.GetTimestamp();
                priorRender = new(image);
                var model = view.DataContext;
                var editor = Property(model, "Editor");
                var target = Property(model, "ActiveTarget");
                var pixels = PixelHash(image);
                var evidence = editor?.GetType().GetMethod("FrameEvidenceFor")?.Invoke(editor, new object[]{image});
                var cost = (Stopwatch.GetTimestamp()-ticks)*1000.0/Stopwatch.Frequency;
                renderLog.WriteLine(JsonSerializer.Serialize(new {
                    ticks, evidence, cost, pixels, width=image.PixelWidth, height=image.PixelHeight,
                    target=Property(target, "Id"), variant=Property(target, "ActiveEditVersionId"),
                    matched=ReferenceEquals(image, Property(view, "Matched"))
                }));
            }
            catch (Exception ex)
            {
                renderLog.WriteLine(JsonSerializer.Serialize(new {error=ex.GetType().Name}));
                CompositionTarget.Rendering -= OnRendering;
            }
        }
        CompositionTarget.Rendering += OnRendering;
        Application.Current.Exit += (_, _) => { CompositionTarget.Rendering -= OnRendering; renderLog.Dispose(); };
