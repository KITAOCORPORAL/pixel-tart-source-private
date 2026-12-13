"""Summarize committed-source RC5 TRX evidence. Never execute tests or publish raw errors."""
import argparse
import csv
import hashlib
import importlib.util
import json
import sys
from pathlib import Path
import xml.etree.ElementTree as ET

sys.dont_write_bytecode=True
REPO=Path(__file__).resolve().parents[5]
HELPER=REPO/'docs/architecture/20261213/evidence/tests/summarize.py'
spec=importlib.util.spec_from_file_location('legacy',HELPER)
legacy=importlib.util.module_from_spec(spec);spec.loader.exec_module(legacy)

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def tsv(path):
    with path.open(encoding='utf-8-sig',newline='') as stream:return list(csv.DictReader(stream,delimiter='\t'))
def write_tsv(path,fields,rows):
    with path.open('w',encoding='utf-8',newline='') as stream:
        writer=csv.DictWriter(stream,fieldnames=fields,delimiter='\t',quoting=csv.QUOTE_ALL,lineterminator='\n')
        writer.writeheader()
        for row in rows:writer.writerow({field:legacy.public(row.get(field,'')) for field in fields})

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root',required=True,type=Path)
    parser.add_argument('--output',required=True,type=Path)
    args=parser.parse_args();root=args.root.resolve()
    if args.output.exists():raise FileExistsError('Use a new report directory')
    receipt=json.loads((root/'candidate.json').read_text(encoding='utf-8-sig'))
    if len(receipt['sourceCommit'])!=40 or receipt['configuration']!='Release' or receipt['customBuildConstants']:
        raise ValueError('Ordinary Release build receipt required')
    candidate=[];supplements=[];evidence=[]
    def read(path,group,project):
        rows=legacy.read_run(path,root,group,project)
        counters=ET.parse(path).find('.//{*}ResultSummary/{*}Counters')
        observed=legacy.counts(rows)
        for field,value in [('total',observed['total']),('passed',observed['Passed']),('failed',observed['Failed']),('executed',observed['Passed']+observed['Failed'])]:
            if counters is None or int(counters.get(field,'-1'))!=value:raise ValueError('TRX counters mismatch: '+str(path))
        if any(int(counters.get(field,'0')) for field in ('error','timeout','aborted','inProgress','pending')):raise ValueError('Incomplete run')
        if int(counters.get('notExecuted','0')) not in (0,observed['NotExecuted']):raise ValueError('Unexpected skip counter')
        evidence.append({'source':path.relative_to(root).as_posix(),'sha256':sha(path),'group':group,**observed})
        return rows
    for project in legacy.PROJECTS:
        path=root/'full'/project/'run.trx'
        run=json.loads(path.with_name('run.json').read_text(encoding='utf-8-sig'))
        if run['sourceCommit']!=receipt['sourceCommit']:raise ValueError('Run source differs from build')
        candidate+=read(path,'candidate',project)
    for path in sorted((root/'isolated').glob('**/run.trx')):
        supplements+=read(path,'isolated/'+path.parent.parent.name+'/'+path.parent.name,'RAWSelectionAssistant.WpfTests')
    governed=[]
    governedPath=root/'governed/RAWSelectionAssistant.WpfTests/main/run.trx'
    if governedPath.exists():
        governed=read(governedPath,'governed/main','RAWSelectionAssistant.WpfTests')+supplements
    coreRepeat=root/'core-independent/R53InteractionTests/run.trx'
    if coreRepeat.exists():
        supplements+=read(coreRepeat,'core-independent/R53InteractionTests','RAWSelectionAssistant.Tests')
    diagnostic=root/'diagnostic-independent/run.trx'
    if diagnostic.exists():
        supplements+=read(diagnostic,'diagnostic-independent','RAWSelectionAssistant.WpfTests')
    p0=root/'p0-independent/run.trx'
    if p0.exists():
        supplements+=read(p0,'p0-independent','RAWSelectionAssistant.Tests')
    # RC4 TSV names are already redacted. Normalize candidate names by the same
    # function before matching; keep every occurrence when redaction collides.
    normalized=set()
    for row in candidate+supplements+governed:
        if id(row) in normalized:continue
        normalized.add(id(row))
        row['row_name']=legacy.public(row['row_name'])
        if row['class'].endswith('UXSimplificationRegressionTests') and row['method']=='ProjectStatesAndViewerUseProductLanguage' and row['outcome']=='Failed':
            row['category']='source-contract-assertion'
            row['reason']='源码字符串断言失败；不从被检查的源码内异常名称推断运行时资源故障'
    rc4root=REPO/'docs/architecture/20261213/evidence/tests/rc4/final01'
    rc4=tsv(rc4root/'candidate.tsv')
    extra=legacy.grouped(supplements);left=legacy.grouped(rc4);right=legacy.grouped(candidate)
    comparison=[]
    for identity in sorted(set(left)|set(right)):
        for index,(old,new) in enumerate(legacy.pair_multiset(left[identity],right[identity]),1):
            comparison.append(dict(zip(('project','class','method','row_name'),identity))|{'occurrence':index,'rc4':old['outcome'] if old else 'Absent','rc5':new['outcome'] if new else 'Absent',
              'rc5_category':new['category'] if new else 'absent','rc5_reason':new['reason'] if new else '未发现于最终全量',
              'independent':' | '.join(x['run']+':'+x['outcome'] for x in extra[identity])})
    missing=[row for row in comparison if row['rc5']=='Absent']
    summary={'sourceCommit':receipt['sourceCommit'],'configuration':'ordinary Windows x64 Release','rc4_source':'03f2d0506722301cf874a66e9f8d8b9a79ddfc8b',
      'rc4':legacy.counts(rc4),'rc5':legacy.counts(candidate),'transition':legacy.transition_report(rc4,candidate),'binary_images':receipt.get('binaryImages',[]),
      'projects':{project:legacy.counts([r for r in candidate if r['project']==project]) for project in legacy.PROJECTS},
      'missing_rc4_rows':len(missing),'supplements':legacy.extra_report(supplements,candidate),'evidence':evidence,
      'limitations':['Full FAIL remains FAIL even when independent PASS exists.','Missing hardware/authorized photos/DPI screenshots are not supplied by synthetic replacements.','Build receipt explicitly identifies source; TRX alone does not establish a Git SHA.','NotExecuted counts come from result nodes; counters total/executed arithmetic is checked.'],
      'status':'PARTIAL' if missing or any(r['outcome']=='Failed' for r in candidate) else 'PASS'}
    if governed:
        fullWpf=[row for row in candidate if row['project']=='RAWSelectionAssistant.WpfTests']
        from collections import Counter
        fullKeys=Counter(legacy.key(row) for row in fullWpf)
        governedKeys=Counter(legacy.key(row) for row in governed)
        summary['governed_wpf']={'counts':legacy.counts(governed),'same_test_multiset_as_full':fullKeys==governedKeys,
            'missing_occurrences':sum((fullKeys-governedKeys).values()),'extra_occurrences':sum((governedKeys-fullKeys).values()),
            'transition':legacy.transition_report(fullWpf,governed),'scope':'main host plus every isolated complete class; separate score, never replaces ordinary full'}
    args.output.mkdir(parents=True,exist_ok=False)
    (args.output/'summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    fields=['run','project','class','method','row_name','outcome','category','reason','source']
    write_tsv(args.output/'candidate.tsv',fields,candidate)
    write_tsv(args.output/'candidate-failures.tsv',fields,[r for r in candidate if r['outcome']!='Passed'])
    write_tsv(args.output/'supplements.tsv',fields,supplements)
    if governed:write_tsv(args.output/'governed-wpf.tsv',fields,governed)
    write_tsv(args.output/'vs-rc4.tsv',list(comparison[0]),comparison)
    print(json.dumps({key:summary[key] for key in ('status','sourceCommit','rc4','rc5','missing_rc4_rows','projects')},ensure_ascii=False))

if __name__=='__main__':main()
