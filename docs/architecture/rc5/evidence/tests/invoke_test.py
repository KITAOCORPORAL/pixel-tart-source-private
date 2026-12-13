"""Capture dotnet output on an already isolated Windows desktop; never alter policy."""
import argparse
import base64
import json
import subprocess
from pathlib import Path

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--arguments-base64',required=True)
parser.add_argument('--log',required=True,type=Path)
args=parser.parse_args()
command=json.loads(base64.b64decode(args.arguments_base64).decode('utf-8'))
if not isinstance(command,list) or not command or command[0]!='test':
    parser.error('Only dotnet test arguments are accepted')
with args.log.open('xb') as log:
    raise SystemExit(subprocess.run(['dotnet',*command],stdout=log,stderr=subprocess.STDOUT).returncode)
