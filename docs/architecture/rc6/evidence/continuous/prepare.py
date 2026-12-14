"""Generate private QA drivers from the RC5 sources. Never modify a project, asset or product binary."""
from pathlib import Path
import sys
base = Path(__file__).resolve().parent
arch = base.parents[2]
docs = arch.parent
old = arch / 'rc5/evidence/delivery'
prior = docs / 'validation/home-selection-delivery-20261212/replay'
sony = docs / 'validation/company-sony-raw-delivery-20261209/desktop'
out = Path(sys.argv[1]).resolve()
out.mkdir(exist_ok=False)

def read(path):
    return path.read_text('utf-8-sig')

def patch(text, old, new, n=1):
    if text.count(old)!=n: raise ValueError(f'Unexpected QA boundary {old!r}')
    return text.replace(old, new)

def save(name, text):
    (out/name).write_text(text, encoding='utf-8')

for f in old.glob('*.cs'):
    if f.stem!='BoundaryProbe': save(f.name,read(f))
def adapt(name, parts):
    text=read(out/name)
    for args in parts: text=patch(text,*args)
    save(name,text)

# Keep the normal, empty workbench. Register the still-empty monitored directory and
# persist a fresh project via the application's own Save command, without pregrading a copy.
text=read(old/'Program.cs')
a=text.index('        Press("添加照片来源目录")'); b=text.index('\n    }',a)
text=text[:a]+'''        Directory.CreateDirectory(P("watch"));Press("添加照片来源目录");Folder(P("watch"));
        Shortcut('S',true);Thread.Sleep(1600);Inventory("empty-saved-ui.json");'''+text[b:]
text=patch(text,'sourceRoot=P("sources")','sourceRoot=P("watch")')
save('Program.cs',text)
adapt('Rc5Raw.cs', [('        Write("rc5-fresh-ready.json",new {workflowProjectId=Doc(work).GetProperty("workflowProjectId").GetGuid()', '''        using var db=new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder{DataSource=P("runtime/Data/pixel-tart.db"), Mode=Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly,Pooling=false}.ToString());
        db.Open();using var q=db.CreateCommand();q.CommandText="SELECT Id FROM Projects WHERE Name=$name AND IsArchived=0";q.Parameters.AddWithValue("$name",NameOfProject);
        var savedProject=Guid.Parse((string)q.ExecuteScalar()!);db.Close();
        Write("rc5-fresh-ready.json",new {workflowProjectId=savedProject''')])
adapt('Driver.Delivery.cs', [('P("sources/B/FRAME.ARW")','SourcePath("B")',2)])
adapt('SelectionPass.cs', [('''Directory.GetFiles(P("sources/" + role), "FRAME.*").Single(path =>
        Path.GetExtension(path).ToLowerInvariant() is ".arw" or ".cr3");''','P("watch/SHOT_"+role+".ARW");')])
# Library ratings are persisted by the asset repository, not by nullable session overrides.
text=read(sony/'Upper.cs')
a=text.index(' if(UpperPhoto(before,"A").GetProperty("sessionRating")');b=text.index('\n',a)
text=text[:a]+'''
        using var ratings=new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder{DataSource=Directory.GetFiles(P("MiddleShotQA.ptlibrary"),"*.db",SearchOption.AllDirectories).Single(),Mode=Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly,Pooling=false}.ToString());
        ratings.Open();using var check=ratings.CreateCommand();check.CommandText="SELECT Rating FROM AssetItems WHERE AssetId=$id";var id=check.Parameters.Add("$id",Microsoft.Data.Sqlite.SqliteType.Text);
        foreach(var label in new[]{"A","B"}){id.Value=UpperPhoto(before,label).GetProperty("assetId").GetString()!;if(Convert.ToInt32(check.ExecuteScalar())!=(label=="A"?4:5))throw new InvalidDataException("Library rating lost after restart");}
        ratings.Close();'''+text[b:]
save('Upper.cs',text)
proj=read(old/'Driver.csproj')
proj=patch(proj,'    <Compile Include="../../../../validation/company-sony-raw-delivery-20261209/desktop/Upper.cs" />','')
proj=proj.replace('../../../../validation/',(docs/'validation').as_posix()+'/')
save('Driver.csproj',proj)
text=read(old/'run.ps1').replace('$PSScriptRoot/../../../../validation/',(docs/'validation').as_posix()+'/').replace('$PSScriptRoot/../../../20261213/',(arch/'20261213').as_posix()+'/')
save('run.ps1',patch(text,'$oldReplay/compare.py','$PSScriptRoot/compare.py'))
text=read(old/'run.py')
text=patch(text,'sys.path.insert(0, str(Path(__file__).resolve().parents[4] / "validation/home-selection-delivery-20261212/replay"))','sys.path.insert(0, str(Path(__file__).resolve().parent))')
text=text.replace("Path(__file__).resolve().parents[4] / 'validation/home-selection-delivery-20261212/entry'",repr(str(prior.parent/'entry')))
save('run.py',text)
for name in ['customer_http.py','compare.py']: save(name,read(prior/name))
for name in ['verify_delivery.py','verify_history_chain.py']: save(name,read(old/name))
adapt('customer_http.py', [('label = source.parent.name',"label = source.stem.removeprefix('SHOT_')"),("(case / 'sources' / label).resolve() == source.parent", "(case / 'watch' / ('SHOT_' + label + '.ARW')).resolve() == source")])
adapt('compare.py',[("src.parent == case / 'sources' / role and src.stem == 'FRAME'", "src == case / 'watch' / ('SHOT_' + role + '.ARW')")])
adapt('verify_delivery.py', [('label = path.parent.name.upper()',"label = path.stem.removeprefix('SHOT_')"),("path.stem.casefold() == 'frame'", "path.name == 'SHOT_' + label + '.ARW'"),("(case / 'sources' / label).resolve()", "(case / 'watch').resolve()"),("Path(__file__).resolve().parents[4] / 'validation'", 'Path('+repr(str(docs/'validation'))+')')])
adapt('verify_history_chain.py',[("(case / 'sources').resolve()", "(case / 'watch').resolve()"),("'FRAME.tif'", "'SHOT_B.tif'"),("Path(t['path']).resolve() == source", "Path(t['path']).resolve() == watched.resolve()"),("require(photo['ProjectId'] == workflow", "require(target['assetId'] == bridge['AssetId'] == asset['AssetId'] and target['libraryId'] == bridge['LibraryId'], 'Capture and studio assets differ')\n        require(photo['ProjectId'] == workflow")])
# The watch order is A (unselected) before B (selected). The first Locate button
# belongs to A and is disabled. Iterate all rows and keep the original enabled,
# visibility, process and verified-match predicate for the selected item.
adapt('SelectionPass.cs', [('var match = AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants, query);', 'foreach (AutomationElement match in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, query))')])
adapt('compare.py',[("Path(t['path']).parent.name for t in state['targets']", "Path(t['path']).stem.removeprefix('SHOT_') for t in state['targets']"),('Expected the two same-name RAWs selected','Expected both watched RAWs selected')])

# A previous capture request must never be consumed by the history process during startup.
adapt('run.ps1',[("if($HistoryMode -ne 'None'){", """if($HistoryMode -ne 'None'){
    $previousRequest=Join-Path $Case 'capture.txt'
    if(Test-Path -LiteralPath $previousRequest){
        Move-Item -LiteralPath $previousRequest -Destination (Join-Path $Case 'previous-capture-request.txt')
    }""")])
