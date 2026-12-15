"""Start a private selection server and a fresh ordinary product window. Only inputs are original ARWs."""
from pathlib import Path
import argparse, importlib.util, json, os, secrets, socket, subprocess, sys, time
from urllib.request import build_opener, ProxyHandler


def run(case, product, service, chrome, driver):
    if os.environ.get('SONY_FLOW_PHASE', 'full') in ('full', 'pv8-delivery'):
        # Fail before creating the project or publishing a private album if the browser driver is absent.
        try:
            from playwright.sync_api import sync_playwright
        except ModuleNotFoundError:
            sys.path.insert(0, str(case.parent / 'python-deps'))
            from playwright.sync_api import sync_playwright
    with socket.socket() as available:
        available.bind(('127.0.0.1',0));port=available.getsockname()[1]
    endpoint=f'http://127.0.0.1:{port}'; env={k:v for k,v in os.environ.items() if not k.startswith(('PIXELTART_','PIXEL_TART_','KITAO_'))}
    env.update(PIXELTART_SELECTION_LOCALDEV_ROOT=str(case/'service-state'),PIXELTART_SELECTION_LOCALDEV_PORT=str(port),PIXELTART_SELECTION_OWNER_KEY=secrets.token_hex(32),PIXELTART_SELECTION_PUBLIC_BASE_URL=endpoint,PIXELTART_SELECTION_ENDPOINT=endpoint+'/')
    with (case/'private/server.log').open('wb') as log:
        server=subprocess.Popen([str(service)],cwd=service.parent,env=env,stdout=log,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            opener=build_opener(ProxyHandler({})); due=time.monotonic()+15
            while time.monotonic()<due:
                if server.poll() is not None: raise RuntimeError('isolated service exited')
                try:
                    with opener.open(endpoint+'/health/ready',timeout=1) as r: v=json.load(r)
                    if v['instanceId']==(case/'service-state/service-instance.id').read_text(encoding='utf-8-sig').strip(): break
                except OSError: pass
                time.sleep(.15)
            else: raise RuntimeError('new isolated service did not start')
            previous=Path(__file__).resolve().parents[2]/'company-confirmed-edit-20261208/replay/desktop.py'
            child=subprocess.Popen([sys.executable,'-B',str(previous),'--cwd',str(driver.parent),'--',str(driver),str(case),str(product)],env=env)
            try:
                while child.poll() is None:
                    if (case/'private/invitation').exists():
                        f=Path(__file__).resolve().parents[1]/'delivery/customer.py'; spec=importlib.util.spec_from_file_location('business_customer',f); customer=importlib.util.module_from_spec(spec);spec.loader.exec_module(customer); customer.customer(case,chrome,endpoint);break
                    time.sleep(.2)
            finally: code=child.wait(timeout=450)
            if code: raise RuntimeError('ordinary UI replay failed; inspect case/ui.log')
        finally:
            if server.poll() is None:server.terminate()
            server.wait(timeout=15)


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    for key in ('case','exe','service','chrome','driver'): p.add_argument(key,type=Path)
    a=p.parse_args();run(*(x.resolve(strict=True) for x in (a.case,a.exe,a.service,a.chrome,a.driver)))
