"""Capture dotnet output on an already isolated Windows desktop; never alter policy."""
import argparse
import base64
import json
import os
import subprocess
from pathlib import Path

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--arguments-base64',required=True)
parser.add_argument('--log',required=True,type=Path)
args=parser.parse_args()
command=json.loads(base64.b64decode(args.arguments_base64).decode('utf-8'))
if not isinstance(command,list) or not command or command[0]!='test':
    parser.error('Only dotnet test arguments are accepted')
cms=os.environ.get('KITAO_CMS_CLOSURE')
if cms == '':
    parser.error('CMS root must be absent or a nonempty explicit path; empty is unsafe')
if not os.environ.get('KITAO_TEST_RESOURCE_ROOT') or os.environ.get('PIXEL_TART_ISOLATED_RUNTIME')!='1' or not os.environ.get('PIXEL_TART_ISOLATED_RUNTIME_ROOT'):
    parser.error('Explicit source and isolated runtime are required')
environment={'cms_root':'absent' if cms is None else 'configured','source_root_explicit':True,
             'isolated_runtime':True,'human_acceptance_enabled':os.environ.get('PIXEL_TART_HUMAN_ACCEPTANCE')=='1',
             'selection_endpoint_configured':bool(os.environ.get('PIXELTART_SELECTION_ENDPOINT'))}
args.log.with_name('environment.json').write_text(json.dumps(environment,indent=2)+'\n',encoding='utf-8')
with args.log.open('xb') as log:
    raise SystemExit(subprocess.run(['dotnet',*command],stdout=log,stderr=subprocess.STDOUT).returncode)
