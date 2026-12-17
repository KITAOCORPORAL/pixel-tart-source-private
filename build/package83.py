"""Package the self-contained WPF application and companion service, then verify every file after extraction."""
import hashlib,json,sys,zipfile,re
from pathlib import Path

def require(value, explanation):
    if not value:
        raise ValueError(explanation)

def sha(file):
    with file.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

def inventory(folder):
    result={}
    for file in sorted(folder.rglob('*')):
        require(not file.is_symlink(), 'Unexpected link')
        if file.is_file():
            name=file.relative_to(folder).as_posix()
            require(file.suffix.lower() not in {'.trx','.pdb','.db','.sqlite','.log','.arw','.cr2','.nef','.jpg','.tif','.pem','.pfx','.key','.user','.env','.tmp'} and not re.search('testhost|xunit|mstest|\\.Tests\\.',name,re.I),'Private or test artifact '+name)
            result[name]={'sha256':sha(file),'bytes':file.stat().st_size}
    return result

def main(root, receipt):
    publish=json.loads((root/'publish.json').read_text('utf-8-sig'))
    source=publish[0]['productVersion'].split('+')[-1]
    require(re.fullmatch('[a-f0-9]{40}', source) and len(publish)==2 and all(r['productVersion']=='2.3.0+'+source for r in publish), 'Source mismatch')
    stage=root/'stage'
    tree=inventory(stage)
    exe='GuangJing-x64/KitaoPhotoSelector.exe'
    service='service/PixelTart.SelectionApi.Server.exe'
    binaries={name:tree['GuangJing-x64/'+name]['sha256'] for name in ('KitaoPhotoSelector.exe','KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll','PixelTart.Modules.AssetLibrary.dll')}
    for name in (service,exe,'GuangJing-x64/THIRD-PARTY-NOTICES.md','service/wwwroot/selection.html','service/wwwroot/selection-client.js','service/wwwroot/selection-client.css','GuangJing-x64/coreclr.dll','service/coreclr.dll'):
        require(name in tree,'Missing '+name)
    zip_path=root/f'GuangJing-RC83-{source[:8]}-win-x64.zip'
    extract=root/'unpacked'
    require(not zip_path.exists() and not extract.exists() and not receipt.exists(), 'Refusing to overwrite a package or evidence')
    with zipfile.ZipFile(zip_path,'x',zipfile.ZIP_DEFLATED,compresslevel=5) as z:
        for name in tree:
            z.write(stage/name,name)
    with zipfile.ZipFile(zip_path) as z:
        require(z.namelist()==list(tree), 'Unexpected archive contents')
        z.extractall(extract)
    require(tree==inventory(extract),'Extracted files differ')
    report=dict(sourceCommit=source,binarySha256=binaries,serviceSha256=tree[service]['sha256'],publish=publish,configuration='Release win-x64 self-contained',entry=exe,service=service,archive=zip_path.name,sha256=sha(zip_path),archiveBytes=zip_path.stat().st_size,extractedFiles=len(tree),extractedBytes=sum(v['bytes'] for v in tree.values()),verifiedEveryFile=True)
    print(json.dumps(report,indent=2))
    receipt.write_text(json.dumps({**report,'files':tree},indent=2)+'\n',encoding='utf-8',newline='\n')

if __name__=='__main__':
    main(Path(sys.argv[1]), Path(sys.argv[2]))
