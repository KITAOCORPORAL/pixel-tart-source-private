from pathlib import Path
import hashlib,json,os,sqlite3,subprocess,sys
repo,work,source,old,new=map(Path,sys.argv[1:]);source=source.resolve()
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
original=sha(source);rows=[]
for ordinal,version in enumerate(['old','new','new','old'],1):
 out=work/('run'+str(ordinal)+'-'+version);out.mkdir();conn=sqlite3.connect(source.as_uri()+'?mode=ro',uri=True);dest=sqlite3.connect(out/'library.db');conn.backup(dest);dest.close();conn.close();(out/'qa-copy').touch()
 for n in ('runtime','LOCALAPPDATA','TEMP','TMP','APPDATA'):(out/n).mkdir()
 env={k:v for k,v in os.environ.items() if not k.startswith(('PIXEL_TART_','PIXELTART_','SONY_','KITAO_'))};env.update(PIXEL_TART_ISOLATED_RUNTIME='1',PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(out/'runtime'))
 for n in ('LOCALAPPDATA','TEMP','TMP','APPDATA'):env[n]=str(out/n)
 product=old if version=='old' else new;driver=work/(version+'-bin')/'GalleryStudy.exe'
 for name in ('KitaoPhotoSelector.dll','PixelTart.Modules.AssetLibrary.dll','RAWSelectionAssistant.Core.dll','PixelTart.Kernel.dll','e_sqlite3.dll','Microsoft.Data.Sqlite.dll'):assert sha(product/name)==sha(driver.parent/name)
 cmd=[sys.executable,'-B',str(repo/'docs/architecture/20261213/evidence/workbench/desktop.py'),'--',str(driver),str(out),str(product),str(repo/'src/RAWSelectionAssistant/App.xaml'),'5000']
 with (out/'launcher.log').open('xb') as f:code=subprocess.run(cmd,env=env,stdout=f,stderr=subprocess.STDOUT).returncode
 assert sha(source)==original
 result=json.loads((out/'measure.json').read_text(encoding='utf-8-sig')) if (out/'measure.json').exists() else None
 rows.append(dict(ordinal=ordinal,version=version,exitCode=code,sourceDbUnchanged=True,result=result,concurrentDiagnostic=True))
 (work/'diagnostic.json').write_text(json.dumps(dict(scope='Phase-only ABBA with same backup; concurrent full tests/DPI, not original independent performance score',sourceDbSha256=original,rows=rows),indent=2))
 print(version,code,result['result'] if result else None,flush=True)
