using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Run from the repository root in a clean checkout of the revision to inspect.
var process = Process.Start(new ProcessStartInfo("git", "ls-files -z") { RedirectStandardOutput=true, StandardOutputEncoding=Encoding.UTF8 })!;
var paths=process.StandardOutput.ReadToEnd().Split('\0',StringSplitOptions.RemoveEmptyEntries);
process.WaitForExit(); if(process.ExitCode!=0 || !paths.Contains("RAWSelectionAssistant.sln")) throw new InvalidDataException();
var output=Directory.CreateDirectory(args.Single()).FullName;
var files=paths.Where(p=>p.StartsWith("src/")).ToArray();
var defs=new[]{"TRACE","WINDOWS","NET","NET10_0","NET10_0_OR_GREATER","NETCOREAPP","NETCOREAPP3_1_OR_GREATER","NET8_0_OR_GREATER","NET9_0_OR_GREATER","WINDOWS10_0_19041_0","WINDOWS10_0_19041_0_OR_GREATER"};
var options=new CSharpParseOptions(LanguageVersion.Latest,preprocessorSymbols:defs);
var flags=new List<(string Kind,string Path,int Line,string Class,string Method,string Detail)>();
var methods=new List<(string Hash,int Lines,string Location)>();
var stats=new List<(string Path,int Lines,int Active,int Classes,int Interfaces,int Records,int Methods)>();
var occurrences=new Dictionary<string,int>();
var privateMethods=new List<(string Name,string Location)>();
var kinds=new HashSet<string>{".cs",".xaml",".html",".css",".js",".cpp"};
var names = new HashSet<string>();
foreach(var path in files.Where(p=>kinds.Contains(Path.GetExtension(p)))) {
    var text=File.ReadAllText(path);
    int count=text.Count(c=>c=='\n')+(text.EndsWith('\n')?0:1);
    if(!path.EndsWith(".cs")) {stats.Add((path,count,0,0,0,0,0));continue;}
    var tree=CSharpSyntaxTree.ParseText(text,options);
    if(tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error)) throw new InvalidDataException(path);
    var root=tree.GetRoot();
    var nodes=root.DescendantNodes().ToArray();
    var active=new HashSet<int>();
    foreach(var tok in root.DescendantTokens()) {
        if(tok.IsKind(SyntaxKind.EndOfFileToken))continue;
        active.Add(tok.GetLocation().GetLineSpan().StartLinePosition.Line);
        if(tok.IsKind(SyntaxKind.IdentifierToken)) occurrences[tok.ValueText]=occurrences.GetValueOrDefault(tok.ValueText)+1;
    }
    stats.Add((path,count,active.Count,nodes.OfType<ClassDeclarationSyntax>().Count(),nodes.OfType<InterfaceDeclarationSyntax>().Count(),nodes.OfType<RecordDeclarationSyntax>().Count(),nodes.OfType<BaseMethodDeclarationSyntax>().Count()));
    foreach(var n in nodes) {
        string? kind=n switch {
            InvocationExpressionSyntax x when x.Expression is MemberAccessExpressionSyntax m && m.Name.Identifier.Text is "Wait" or "WaitAll" or "WaitAny" or "GetResult" or "Sleep" => "wait",
            MemberAccessExpressionSyntax e when e.Name.Identifier.Text=="Result" => "result-member",
            CatchClauseSyntax c when c.Block.Statements.Count==0 => "empty-catch",
            MethodDeclarationSyntax m when m.Modifiers.Any(SyntaxKind.AsyncKeyword)&&m.ReturnType.ToString()=="void" => "async-void",
            InvocationExpressionSyntax x when x.Expression.ToString().EndsWith(".GetInvocationList") => "dynamic-callback",
            InvocationExpressionSyntax x when Regex.IsMatch(x.Expression.ToString(),@"\b(File\.(ReadAllBytes|ReadAllText|WriteAllText|Copy|Delete)|SHA256.HashData|Directory.GetFiles)$") => "sync-io",
            InvocationExpressionSyntax x when Regex.IsMatch(x.Expression.ToString(),@"(ExecuteReader|ExecuteScalar|ExecuteNonQuery|OpenConnection|Query|Load)Async$") && x.Ancestors().Any(a=>a is CommonForEachStatementSyntax or ForStatementSyntax or WhileStatementSyntax) => "loop-query",
            AssignmentExpressionSyntax a when a.IsKind(SyntaxKind.AddAssignmentExpression)&&a.Right is AnonymousFunctionExpressionSyntax => "lambda-subscription",
            ObjectCreationExpressionSyntax o when Regex.IsMatch(o.Type.ToString(),@"(FileStream|SemaphoreSlim|CancellationTokenSource|HttpClient|MemoryStream|SqliteConnection|Timer)$") && !o.Ancestors().Any(a=>a is UsingStatementSyntax || a is LocalDeclarationStatementSyntax d && d.UsingKeyword!=default) => "ownership-review",
            InvocationExpressionSyntax x when x.Expression.ToString()=="Task.Run" && x.Parent is ExpressionStatementSyntax or AssignmentExpressionSyntax => "task-ownership",
            _=>null
        };
        if(n is not BaseMethodDeclarationSyntax && kind is null) continue;
        var loc=n.GetLocation().GetLineSpan(); var line=loc.StartLinePosition.Line+1;
        var owner=string.Join('.',n.Ancestors().OfType<TypeDeclarationSyntax>().Reverse().Select(t=>t.Identifier.Text));
        var mname=n.AncestorsAndSelf().OfType<BaseMethodDeclarationSyntax>().FirstOrDefault() switch { MethodDeclarationSyntax m=>m.Identifier.Text, ConstructorDeclarationSyntax=>".ctor", _=>n.AncestorsAndSelf().OfType<PropertyDeclarationSyntax>().FirstOrDefault()?.Identifier.Text??"<member>" };
        if(n is BaseMethodDeclarationSyntax b) {
            var length=loc.EndLinePosition.Line-line+2;
            var where=$"{path}:{line} {owner}.{mname}";
            var body=(SyntaxNode?)b.Body??b.ExpressionBody;
            if(body!=null && length>=12) methods.Add((Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0',body.DescendantTokens().Select(t=>t.Text))))),length,where));
            if(b is MethodDeclarationSyntax m && m.Modifiers.Any(SyntaxKind.PrivateKeyword))privateMethods.Add((mname,where));
            if(length>=100)flags.Add(("long-method",path,line,owner,mname,length.ToString()));
        } else flags.Add((kind!,path,line,owner,mname,n switch {InvocationExpressionSyntax i=>i.Expression.ToString().Split('(')[0].Split('\n')[0].Trim(),CatchClauseSyntax c=>c.Declaration?.Type.ToString()??"all",ObjectCreationExpressionSyntax o=>o.Type.ToString(),AssignmentExpressionSyntax a=>a.Left.ToString(),_=>""}));
    }
    foreach(var comment in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.SingleLineCommentTrivia)||t.IsKind(SyntaxKind.MultiLineCommentTrivia)))
        if(Regex.IsMatch(comment.ToString(),@"\b(TODO|FIXME)\b",RegexOptions.IgnoreCase)) flags.Add(("todo",path,comment.GetLocation().GetLineSpan().StartLinePosition.Line+1,"","",""));
}
var projects=files.Where(p=>p.EndsWith(".csproj")).ToDictionary(p=>Path.GetFileNameWithoutExtension(p),p=>XDocument.Load(p).Descendants("ProjectReference").Select(e=>Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\','/'))).Distinct().Order().ToArray());
var cycles=new List<string>();
void Walk(string next,List<string> seen){ if(seen.Contains(next)){cycles.Add(string.Join(" -> ",seen.Append(next)));return;} if(projects.TryGetValue(next,out var deps))foreach(var dep in deps) Walk(dep,[..seen,next]); }
foreach(var key in projects.Keys) Walk(key,[]);
var dup=methods.GroupBy(m=>m.Hash).Where(g=>g.Count()>1).Select(g=>g.Select(x=>x.Location).ToArray()).ToArray();
var xaml=string.Join('\n',files.Where(f=>f.EndsWith(".xaml")).Select(File.ReadAllText));
var singles=privateMethods.Where(m=>occurrences[m.Name]==1 && !xaml.Contains(m.Name,StringComparison.Ordinal)).Select(m=>m.Location).ToArray();
var result = new {sourceFiles=stats.Count,sourceLines=stats.Sum(x=>x.Lines), byExtension=stats.GroupBy(s=>Path.GetExtension(s.Path)).Select(g=>new { extension=g.Key,files=g.Count(),physicalLines=g.Sum(x=>x.Lines)}), csTokenStartLines=stats.Sum(x=>x.Active), classes=stats.Sum(x=>x.Classes),interfaces=stats.Sum(x=>x.Interfaces),records=stats.Sum(x=>x.Records),methods=stats.Sum(x=>x.Methods),topFiles=stats.OrderByDescending(x=>x.Lines).Take(20).Select(x=>new{x.Path,x.Lines}), topMethods=methods.OrderByDescending(x=>x.Lines).Take(25).Select(x=>new{x.Location,x.Lines}), projects,cycles, flagCounts=flags.GroupBy(f=>f.Kind).ToDictionary(g=>g.Key,g=>g.Count()),duplicateBodies=dup,singleMentionNoXaml=singles, census=paths.Where(p=>!p.StartsWith("docs/architecture/20261213/")).GroupBy(p=>p.Contains('/')?p.Split('/')[0]:"root").Select(g=>new{area=g.Key,tracked=g.Count(),cs=g.Count(x=>x.EndsWith(".cs")),projects=g.Count(x=>x.EndsWith(".csproj"))}) };
File.WriteAllText(Path.Combine(output,"inventory.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
File.WriteAllLines(Path.Combine(output,"review.tsv"),flags.Select(x=>$"{x.Kind}\t{x.Path}\t{x.Line}\t{x.Class}\t{x.Method}\t{x.Detail.Replace('\t',' ').Replace('\n',' ').Replace('\r',' ')}").Prepend("type\tfile\tline\tclass\tmember\tdetail"));
File.WriteAllLines(Path.Combine(output,"files.tsv"),stats.Select(x=>$"{x.Path}\t{x.Lines}\t{x.Active}\t{x.Classes}\t{x.Interfaces}\t{x.Records}\t{x.Methods}").Prepend("path\tlines\tcsTokenStartLines\tclass\tinterface\trecord\tmethods"));
