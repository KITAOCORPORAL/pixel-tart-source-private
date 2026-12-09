"""Exercise the chooser's real button in a private desktop with isolated stores and a loopback bridge.
The public transport alone is substituted in this copy. The device-grant API, gateway checks,
Web UI, credential expiry, idempotency and persisted booking use the shipping implementations.
"""
import argparse
from contextlib import closing
import http.client
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import sqlite3
import sys
import tkinter as tk
from tkinter import ttk
import uuid
from unittest.mock import patch

import issue_schedule
import launch_demo as launch
import trusted_phone as phone
from verify_original_pages import ordinary_browser, private_window_check, state_on_disk


def require(test, msg):
    if not test: raise RuntimeError(msg)


def run(original_cfg, production_profile, root, chrome):
    private_window_check()   # Never open acceptance windows on the photographer's desktop.
    root.mkdir(exist_ok=False); issue_schedule.private_directory(root)
    official = launch.load(production_profile); cfg = launch.load(original_cfg)
    profile = dict(official); copy_sched = root/'schedule'; copy_sel = root/'selection'
    (copy_sched/'Data').mkdir(parents=True); (copy_sel/'Data').mkdir(parents=True); (root/'verified-links').mkdir()
    original_db = Path(official['scheduleRoot'])/'Data/pixel-tart.db'; dbfile=copy_sched/'Data/pixel-tart.db'
    with closing(sqlite3.connect(original_db.resolve().as_uri()+'?mode=ro',uri=True)) as source, closing(sqlite3.connect(dbfile)) as target: source.backup(target)
    (copy_sched/'schedule-owner.key').write_text(secrets.token_hex(32),encoding='utf-8')
    source = Path(official['selectionRoot']); shutil.copy2(source/'Data/selection-v1.json',copy_sel/'Data/selection-v1.json');shutil.copytree(source/'Objects',copy_sel/'Objects');(copy_sel/'service-instance.id').write_text(uuid.uuid4().hex,encoding='utf-8')
    before_sel=(copy_sel/'Data/selection-v1.json').read_bytes()
    socks=[]
    for key in ('selectionPort','schedulePort','httpsPort','listenPort'):
        sock=socket.socket(); sock.bind(('127.0.0.1',0));cfg[key]=sock.getsockname()[1];socks.append(sock)
    for sock in socks:sock.close()
    origin='https://127.0.0.1:'+str(cfg['listenPort']);selection_settings=root/'selection-settings.json';selection_settings.write_text(json.dumps({'origin':origin,'ownerKey':secrets.token_hex(32)}),encoding='utf-8')
    for kind in ('schedule','selection'):
        invite=phone.read_link(cfg[kind+'InviteFile'],kind);local=root/(kind+'-original.txt');local.write_text(origin+invite['suffix'],encoding='utf-8');shutil.copy2(local,root/'verified-links'/(kind+'.txt'));cfg[kind+'InviteFile']=str(local)
    cfgfile=root/'config.json';pfile=root/'profile.json';profile.update(scheduleRoot=str(copy_sched),selectionRoot=str(copy_sel),selectionSettings=str(selection_settings));cfgfile.write_text(json.dumps(cfg),encoding='utf-8');pfile.write_text(json.dumps(profile),encoding='utf-8')
    cfg, inv, specs,store=launch.plan(cfgfile,pfile);ids={}
    def records(table):
        with closing(sqlite3.connect(dbfile.resolve().as_uri()+'?mode=ro',uri=True)) as db:return db.execute('SELECT * FROM '+table+' ORDER BY rowid').fetchall()
    previous=records('ScheduleDevices');before_booking=records('ShootBookings');before_events=records('BookingMutationReceipts');original_bytes=(root/'schedule-original.txt').read_bytes(); private_old=(root/'verified-links/schedule.txt').read_bytes()
    def copy_origin(c,strict):c['nodeIp']='127.0.0.1';return origin
    def copy_connect(uri,ip):
        require(ip=='127.0.0.1' and uri.port==cfg['listenPort'], 'test destination escaped isolated bridge')
        return http.client.HTTPConnection(ip,uri.port,timeout=5)
    def descendants(w):
        yield w
        for child in w.winfo_children():yield from descendants(child)
    counters={'click':0,'uiSuccess':False,'firstInterrupted':False}
    actual_loop=tk.Tk.mainloop
    def drive(view,*args):
        def fire():
            buttons=[w for w in descendants(view) if isinstance(w,ttk.Button) and w.cget('text')=='为此预约签发新邀请']
            if len(buttons)==1 and counters['click']==0:
                counters['click']+=1; buttons[0].invoke(); view.after(100,fire)
            elif len(buttons)==1 and counters['click']==1 and not buttons[0].instate(['disabled']):
                # Simulate a lost acknowledgement after the real server committed its grant.
                counters['firstInterrupted']=True;counters['click']+=1;buttons[0].invoke();view.after(100,fire)
            elif not buttons and counters['click']==2:
                counters['uiSuccess']=len([w for w in descendants(view) if isinstance(w,ttk.Entry)])==2;view.destroy()
            else:view.after(100,fire)
        view.after(350,fire);view.after(45000,lambda:view.destroy() if view.winfo_exists() else None);return actual_loop(view,*args)
    real_issue=issue_schedule.issue;calls=[]
    def lose_first(*args):
        token=real_issue(*args);calls.append(args[2]);
        if len(calls)==1:raise RuntimeError('隔离测试：设备已签发，响应中断；请重试。')
        return token
    try:
        for k in launch.NAMES:
            ids[k]=launch.ensure(k,specs[k],store)
        with patch.object(phone,'trusted_origin',side_effect=copy_origin),patch.object(phone,'TailnetHTTPSConnection',side_effect=copy_connect),patch.object(tk.Tk,'mainloop',new=drive),patch.object(issue_schedule,'issue',side_effect=lose_first):
            start, links=launch.restore(cfgfile,pfile);require(start['pages']['schedule']==launch.EXPIRED and 'schedule' not in links,'old schedule not expired');launch.present(cfgfile,pfile,start,links)
            require(counters=={'click':2,'uiSuccess':True,'firstInterrupted':True} and len(calls)==2 and calls[0]==calls[1],'UI grant or idempotent retry failed')
            issue_schedule.activate(cfgfile,pfile);require(len(calls)==2,'success retry wrote another grant')
            done,links=launch.restore(cfgfile,pfile);require(done['pages']=={'selection':'ready','schedule':'ready'},'original album or new grant unavailable')
        current=phone.current_schedule_invite(cfgfile,inv['schedule']);require(current['id']==inv['schedule']['id'] and current['token']!=inv['schedule']['token'],'wrong new device grant')
        pointer=launch.load(root/'current-schedule-invite.json');require(pointer['operation']==calls[0],'lost operation identity')
        after=records('ScheduleDevices');require(len(after)==len(previous)+1 and after[:-1]==previous,'expected exactly one independent device');require(before_events==records('BookingMutationReceipts') and before_booking==records('ShootBookings'),'booking changed')
        require((root/'schedule-original.txt').read_bytes()==original_bytes and (root/'verified-links/schedule.txt').read_bytes()==private_old and before_sel==(copy_sel/'Data/selection-v1.json').read_bytes(),'input invitation or album changed')
        require(launch.get(cfg['listenPort'],'/v1/schedule/session',inv['schedule']['token'])[0]==401 and issue_schedule.check_booking(cfg['schedulePort'],inv['schedule'])=='expired','original credential accepted')
        active=state_on_disk(dbfile,current['id']);browser=ordinary_browser(chrome,{'schedule':'http://127.0.0.1:'+str(cfg['listenPort'])+current['suffix']},{'schedule':{'booking':{'http':200}}},active,headed=True)
        require(browser['schedule']['bookingDetailsVisible'] and browser['schedule']['revision']==2,'new QR did not reach intended appointment');require(all(launch.listener(specs[k][2]).pid==saved['pid'] for k,saved in ids.items()),'unexpected service restart')
        return {'source':'private data copies, replacement loopback transport on private Windows desktop', 'normalButtonInvocations':2,'lostAcknowledgementAfterFirstCommit':True,'sameOwnerOperationOnRetry':True,'newDeviceCount':1,'successfulRepeatIssuedZeroDevices':True,'originalInviteFilesUnchanged':True,'oldGrant':'401','unmodifiedOriginalDeviceRows':len(previous),'selectionStateIdentical':True,'sameThreeProcesses':True,'bookingAndMutationRowsUnchanged':True,'browser':browser}
    finally:
        for k,saved in ids.items():
            cmd,env,port=specs[k];proc=launch.listener(port)
            if proc and proc.pid==saved['pid'] and proc.create_time()==saved['created'] and launch.owned(proc,k,cmd,env): proc.terminate();proc.wait(timeout=15)


if __name__=='__main__':
    p=argparse.ArgumentParser(); p.add_argument('config',type=Path);p.add_argument('profile',type=Path);p.add_argument('new_private_run',type=Path);p.add_argument('chrome',type=Path);p.add_argument('output',type=Path);a=p.parse_args()
    r=run(a.config.resolve(strict=True),a.profile.resolve(strict=True),a.new_private_run.resolve(),a.chrome);a.output.write_text(json.dumps(r,indent=2,ensure_ascii=False)+'\n',encoding='utf-8');print('Isolated approval, retry, reopening and old credential rejection verified.')
