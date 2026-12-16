"""Atomically publish a verified sibling RC8.2 profile after the original has been backed up."""
import argparse,json,os,hashlib
from pathlib import Path
p=argparse.ArgumentParser(description=__doc__)
for name in ['entry','temporary','backup','old_manifest','new_manifest']:p.add_argument(name,type=Path)
a=p.parse_args();entry=a.entry.resolve(strict=True);current=entry/'profile.json';tmp=a.temporary.resolve(strict=True);old=json.loads(a.old_manifest.read_bytes());new=json.loads(a.new_manifest.read_bytes())
def digest(f):return hashlib.sha256(f.read_bytes()).hexdigest()
assert tmp.parent==entry and current.exists() and not (entry/'active.json').exists()
assert current.read_bytes()==a.backup.read_bytes()
prior=json.loads(current.read_bytes());candidate=json.loads(tmp.read_bytes())
assert prior['sourceCommit']==old['sourceCommit'] and prior['sha256']==old['binarySha256']
assert candidate['sourceCommit']==new['sourceCommit'] and candidate['sha256']==new['binarySha256']
assert Path(candidate['experienceDirectory']).resolve()==entry and Path(prior['experienceDirectory']).resolve()==entry
assert Path(candidate['productDirectory']).resolve()==(a.new_manifest.parent/'unpacked/GuangJing-x64').resolve()
assert Path(prior['productDirectory']).resolve()==(a.old_manifest.parent/'unpacked/GuangJing-x64').resolve()
assert all(digest(Path(candidate['productDirectory'])/name)==value for name,value in new['binarySha256'].items())
os.replace(tmp,current)
assert json.loads(current.read_bytes())==candidate
