"""Prove an unchanged WPF partition's discovery and executed data-row multiplicities.
Grouped results remain independent supplements, never replace the interrupted full run.
"""
import argparse,collections,hashlib,json,re,xml.etree.ElementTree as ET
from pathlib import Path
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--root',required=True,type=Path);p.add_argument('--mode',choices=['discovery','results'],required=True);a=p.parse_args()
groups=json.loads((a.root/'groups.json').read_bytes())
def names(path):
 return collections.Counter(line[4:].rstrip() for line in path.read_text(encoding='utf-8-sig').splitlines() if line.startswith('    '))
all_names=names(a.root/'all-discovery.log')
partition=collections.Counter()
counts={}
for group in groups:
 rows=names(a.root/(group['name']+'.discovery.log'))
 if not rows:raise ValueError('Empty group '+group['name'])
 counts[group['name']]=sum(rows.values());partition.update(rows)
if not all_names or all_names!=partition:raise ValueError('Partition missing or duplicate discovery occurrences')
result=dict(discoveryComplete=True,allOccurrences=sum(all_names.values()),groupCounts=counts,scope='Exhaustive grouped supplement; original full process remains separately failed')
if a.mode=='results':
 actual=collections.Counter();outcomes=collections.Counter();guards=[]
 for group in groups:
  folder=a.root/group['name']/'full/RAWSelectionAssistant.WpfTests'
  tree=ET.parse(folder/'run.trx');rows=tree.findall('.//{*}UnitTestResult');c=tree.find('.//{*}Counters')
  if c is None or int(c.get('total','-1'))!=len(rows):raise ValueError('Incomplete TRX '+group['name'])
  expected=names(a.root/(group['name']+'.discovery.log'))
  observed=collections.Counter(r.get('testName') for r in rows)
  if observed!=expected:raise ValueError('Executed row multiset differs '+group['name'])
  actual.update(observed);outcomes.update(r.get('outcome') for r in rows)
  guard=json.loads((folder/'guard.json').read_bytes())
  if guard['stopped'] or guard['samples']<=0:raise ValueError('Guard interrupted group '+group['name'])
  guards.append(dict(group=group['name'],**guard))
 if actual!=all_names:raise ValueError('Overall execution coverage differs')
 result.update(executionComplete=True,outcomes=dict(outcomes),guards=guards)
(a.root/(a.mode+'-coverage.json')).write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
print(json.dumps(result))
