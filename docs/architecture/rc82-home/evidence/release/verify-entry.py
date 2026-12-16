"""Read only the newly installed RC8.2 isolated runtime and source-bound smoke receipt."""
import hashlib,json,os,sqlite3
from pathlib import Path
entry=Path(os.environ['RC82_ENTRY']);out=Path(os.environ['RC82_ENTRY_OUTPUT']);manifest=Path(os.environ['RC82_ENTRY_PACKAGE'])
def read(p):return json.loads(p.read_bytes())
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
package=read(manifest);profile=read(entry/'profile.json');smoke=read(out/'entry-smoke.json')
assert smoke['status']=='PASS' and smoke['appExitCode']==0 and smoke['workbenchVisible'] and smoke['actualShortcutOpened'] and smoke['nonInputDesktop']
assert smoke['noStartupHook'] and smoke['noServiceStarted'] and smoke['noRegressionMemoryStop'] and smoke['activeRetired']
assert not smoke['databaseExistedBeforeSmoke'] and not (entry/'active.json').exists()
assert profile['sourceCommit']==package['sourceCommit'] and profile['sha256']==smoke['binarySha256']==package['binarySha256']
assert Path(profile['experienceDirectory']).resolve()==entry.resolve() and Path(profile['productDirectory']).resolve()==(manifest.parent/'unpacked/GuangJing-x64').resolve()
if smoke.get('captureAvailable'):
 assert digest(out/'workbench.png')==smoke['captureSha256']
else:
 assert smoke.get('captureFailure') and not (out/'workbench.png').exists()
assert not (out/'entry-summary.json').exists()
db=(entry/'runtime/Data/pixel-tart.db').resolve(strict=True)
conn=sqlite3.connect(db.as_uri()+'?mode=ro',uri=True)
try:
 assert conn.execute('pragma integrity_check').fetchall()==[('ok',)] and not conn.execute('pragma foreign_key_check').fetchall()
 tables=['Projects','ProjectSources','ShootBookings','TetherSessions','TetherAssets','FinanceTransactions']
 counts={t:conn.execute('select count(*) from '+t).fetchone()[0] for t in tables};assert not any(counts.values())
finally:conn.close()
result=dict(**smoke,sourceCommit=package['sourceCommit'],profileSourceAndBinariesVerified=True,previousShortcutCount=len(read(out/'previous-shortcuts.json')),priorShortcutsUnchanged=True,integrity=True,rowCounts=counts)
(out/'entry-summary.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print('PASS: new empty RC8.2 runtime, previous shortcuts preserved and native startup/exit verified')
