"""Generate a QA-only native replay for a separate copy of the just-delivered project."""
from pathlib import Path
import subprocess, sys
base = Path(__file__).resolve().parent
folder, source = map(lambda arg: Path(arg).resolve(), sys.argv[1:])
subprocess.run([sys.executable, '-B', str(base/'prepare.py'), str(folder)], check=True)
program = folder/'Program.cs'
code = program.read_text('utf-8')
point = '        if(args.Length==3 && args[2]=="history-read")'
if code.count(point) != 1:
    raise ValueError('Driver entry changed')
replay = '''        if(args.Length==3 && args[2]=="rc6-view")return RunPass("view",true,CheckInteractiveView)?0:1;
        if(args.Length==3 && args[2]=="rc6-modes")return RunPass("modes",true,()=>
        {
            DeliveryWaitDarkroom();
            VisibleName("PhotoStrip",ControlType.List);
            void InspectFrame(string label,bool pro,bool expanded)
            {
                JsonElement record=default;
                Until(()=>{
                    record=ObservePhoto(label,"B");
                    return record.GetProperty("pro").GetBoolean()==pro &&
                        record.GetProperty("expanded").GetBoolean()==expanded &&
                        record.GetProperty("strip").GetBoolean() &&
                        record.GetProperty("matchedSize")[0].GetInt32()==1600;
                },"completed mode and visible graph layout "+label,30);
                Thread.Sleep(450);
                record=ObservePhoto(label,"B");
                Write(label+".private.json",record);
                File.WriteAllText(P("capture.txt"),label);
                Until(()=>File.Exists(P(label+".png")),"rendered "+label,15);
                Thread.Sleep(450);
            }
            Press("R53SimpleMode");InspectFrame("rc6-simple",false,false);
            Press("R53ProMode");VisibleName("＋ 节点库");InspectFrame("rc6-professional",true,true);
            Press("节点图");InspectFrame("rc6-toggle",true,false);
            Press("节点图");InspectFrame("rc6-restore",true,true);
            Press("R53SimpleMode");InspectFrame("rc6-return",false,false);
        })?0:1;
'''
program.write_text(code.replace(point, replay+point), 'utf-8')
# Preserve the original watched file identity, even though the replay is isolated again.
selection = folder/'SelectionPass.cs'
text = selection.read_text('utf-8')
expr = 'P("watch/SHOT_"+role+".ARW")'
if text.count(expr) != 1:
    raise ValueError('Photo resolver changed')
selection.write_text(text.replace(expr, 'Path.Combine(@"'+str(source/'watch').replace('"','""')+'", "SHOT_"+role+".ARW")'), 'utf-8')
obs = base.parents[2].parent/'validation/company-sony-raw-delivery-20261209/desktop/observer'
output = folder.parent/'frame-observer'
output.mkdir(exist_ok=False)
for file in obs.glob('*.cs*'):
    content = file.read_text('utf-8-sig')
    if file.name == 'StartupHook.cs':
        content = content.replace('    static object? Snapshot(', '''    static bool Visible(string name, DependencyObject? parent=null)
    {
        parent ??= Application.Current.MainWindow;
        if(parent is FrameworkElement e && e.Name==name && e.IsVisible && e.ActualHeight>1) return true;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            if(Visible(name,VisualTreeHelper.GetChild(parent,i)))return true;
        return false;
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,string> KnownHashes=new();
    static string? PixelHash(BitmapSource? image)
    {
        if (image is null) return null;
        int stride=checked((image.PixelWidth*image.Format.BitsPerPixel+7)/8);
        // Bound read-only QA copies and cache only frozen WPF buffers. Never retain the image.
        if(image.IsFrozen && KnownHashes.TryGetValue(image,out var existing)) return existing;
        using var sha=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        var pixels=new byte[checked(stride*16)];
        for(int y=0;y<image.PixelHeight;y+=16)
        {
            int rows=Math.Min(16,image.PixelHeight-y);
            image.CopyPixels(new Int32Rect(0,y,image.PixelWidth,rows),pixels,stride,0);
            sha.AppendData(pixels,0,rows*stride);
        }
        string result=Convert.ToHexString(sha.GetHashAndReset());
        if(image.IsFrozen) KnownHashes.Add(image,result);
        return result;
    }
    static object? Snapshot(''').replace('return new {mode=Prop(view,"Mode")', 'return new {pro=Visible("R53SerialNodes"),expanded=Visible("R53NodeContent"),strip=Visible("PhotoStrip"),originalHash=PixelHash(original),matchedHash=PixelHash(matched),mode=Prop(view,"Mode")')
    if file.suffix == '.csproj':
        content=content.replace('../../../home-selection-delivery-20261212', (obs.parents[2]/'home-selection-delivery-20261212').as_posix())
    (output/file.name).write_text(content,'utf-8')
(folder/'View.cs').write_bytes((base/'View.cs.txt').read_bytes())
