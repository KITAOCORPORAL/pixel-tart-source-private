"""Create a credential-free member package from an approved local LAN entry.

Run with a private JSON configuration outside Git. This command never joins a
room, requests invitations, opens a browser or changes trust/network settings.
"""
import argparse
import hashlib
import html
import ipaddress
import json
from pathlib import Path
import shutil
from urllib.parse import urlsplit
from uuid import UUID
from zipfile import ZipFile, ZIP_DEFLATED

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--config',required=True)
parser.add_argument('--output',required=True)
args=parser.parse_args()
cfg=json.loads(Path(args.config).read_text('utf-8-sig'))
url=cfg['memberBaseUrl']
target=urlsplit(url)
if target.scheme!='https' or not target.hostname or target.username or target.password:
    raise ValueError('Expected credential-free HTTPS member entry')
if target.query or target.fragment:
    raise ValueError('Member entry must not contain query or fragment credentials')
address=ipaddress.ip_address(target.hostname)
if not address.is_private or address.is_loopback or address.is_unspecified:
    raise ValueError('Expected an approved private, non-loopback LAN address')
room=UUID(cfg['roomId'])
if target.path!='/r/'+room.hex+'/workbench.html':
    raise ValueError('Entry does not belong to the configured room')
certificate=Path(cfg['publicCertificate']).resolve(strict=True)
digest=hashlib.sha256(certificate.read_bytes()).hexdigest().upper()
if digest!=cfg['certificateSha256'].upper():
    raise ValueError('Public certificate digest does not match approved binding')
project=UUID(cfg['projectId'])
out=Path(args.output).resolve()
if out.exists():
    raise FileExistsError('Keep existing delivery; choose a fresh output directory')
out.mkdir(parents=True)
folder=out/'公司策划候选成员入口'
folder.mkdir()
public_info={'schema':1,'purpose':'guangjing-planning-candidate-member-entry','projectId':str(project),
    'roomId':str(room),'memberBaseUrl':url,'certificateSha256':digest,
    'isolationLabel':cfg.get('isolationLabel','独立试用副本')}
(folder/'入口.json').write_text(json.dumps(public_info,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
shutil.copyfile(certificate,folder/'策划服务-公开证书.cer')
(folder/'核验连接.ps1').write_text(Path(__file__).with_name('verify_connection.ps1').read_text('utf-8-sig'),encoding='utf-8-sig')
(folder/'直接进入候选房间.url').write_text('[InternetShortcut]\nURL='+url+'\n',encoding='utf-8')
title=html.escape(cfg.get('projectTitle','光镜策划项目'))
page='''<!doctype html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="referrer" content="no-referrer"><meta http-equiv="Content-Security-Policy" content="default-src 'none';style-src 'unsafe-inline';form-action 'none';base-uri 'none'"><title>光镜策划候选成员入口</title><style>*{box-sizing:border-box}body{margin:0;background:#f3f4ee;color:#243b31;font:16px/1.7 system-ui,'Microsoft YaHei',sans-serif}main{max-width:680px;margin:auto;padding:45px 24px}h1{font-size:30px;line-height:1.3}.go{display:inline-block;background:#285440;color:white;border-radius:6px;padding:12px 20px;text-decoration:none}a:focus-visible{outline:3px solid #b75a21;outline-offset:4px}small{color:#5d6b62}section{border-top:1px solid #c7d0c8;margin-top:24px;padding-top:12px}</style></head><body><main><small>光镜 · 策划协作 · 独立候选</small><h1>PROJECT</h1><p>项目 #PROJECTID · 独立试用副本，原项目继续使用原部署。</p><p><a class="go" rel="noreferrer" href="ENTRY">打开候选房间加入页</a></p><p>首次加入由负责人为你生成本人邀请，通过私下渠道交付。这个包没有邀请码、成员身份或负责人凭据。</p><section><p>用笔记本公司 Wi-Fi 下的普通 Edge 打开。若出现证书警告，保留错误码并停在警告页，不点继续、不填任何码。运行同目录「核验连接.ps1」，把第一个失败点交给 A 端负责人或公司 IT。</p><p>无警告加入后先核对项目和本人署名，再从「当天通告 → 衣领近景通告 → 当前镜头」开始。图片和备注读取的是 A 端候选副本；本页不会读取 A 的盘符。</p><p><a href="IT-HANDOFF.txt">公司 IT 核对单</a> · <a href="先读我.md">首次接手说明</a></p></section></main></body></html>'''
page=page.replace('PROJECTID',project.hex[:8]).replace('PROJECT',title).replace('ENTRY',html.escape(url,quote=True))
(folder/'打开团队策划候选.html').write_text(page,encoding='utf-8')
readme=f'''# 光镜策划候选成员入口

解压后先用普通 Edge 打开「打开团队策划候选.html」，点击「打开候选房间加入页」。此 ZIP 无需 GitHub、Codex 历史或 A 机盘符。

A 是发布端负责人，B 是公司 Wi-Fi 笔记本浏览器成员。当前对象为《{cfg.get('projectTitle','光镜策划项目')}》独立副本，项目 `#{project.hex[:8]}`、房间 `#{room.hex[:8]}`；正式房间和此副本互不写入。Codex 登录与光镜成员身份各自独立，B 需要负责人为本人生成邀请。

正常 Edge 无警告看到「进入策划」后，再让负责人私发本人邀请。核对项目及署名，从「当天通告」找到衣领通告和它当前关联的镜头，进入外套、看大图并返回，再保存一条已约定的备注；由 A 负责人读回。关窗重开后重新核对。实际镜号、时间及图片以候选保存记录为准。

若遇警告或连不上，先运行「核验连接.ps1」。诊断只读，不导入证书、不跳过 TLS、不加入房间，也不会索取邀请。保留 TCP、名称和证书链的第一处实际失败。A 的结果不能代填 B，浏览器自动检查不能代填摄影师体验。

可转给 A 的话：「我已无警告打开候选加入页，请在这个独立副本为我生成本人邀请，私下发给我；我加入后会回报署名与页面。」

另一句：「我已在约定条目保存备注，请从候选负责人入口读回作者、正文和关联镜头。」

已知 A 的默认信任状态与 B 本轮现场结果分别记录；旧 B 成功属于用户既有观察，不代表 B 当前已验。证书公开文件仅供 IT 比对，不要自行安装。遇证书警告请停下。
'''
(folder/'先读我.md').write_text(readme,encoding='utf-8')
handoff=f'''光镜策划候选 IT 核对单

本包只提供不含身份的独立房间基础地址：
{url}

允许监听：A 本机回环 + 当前有线 IPv4 {target.hostname}，TCP {target.port}。不使用任何公网代理、手机网关或 Funnel。路由和防火墙是否可供 B 的 Wi-Fi 到达，由 B 自己执行本包核验；A 本机探测不代填 B。

复用此前交给新笔记本的同一公开叶证书。DER SHA-256：
{digest}

此叶证书的 SAN/有效期仍以本包实际公开证书和核验结果为准。若链不受信，请由 IT 按公司既有批准方式处理指定终端，或安排签发含当前服务名称/IP、服务器用途和完整受信链的证书。脚本不会安装信任。不要用忽略警告、-k 或全局忽略校验代替验收。

请复测 TCP → 默认TLS名称与链 → 无警告加入页 → 本人邀请与权限 → 项目图片 → 本人保存 → A读回。邀请码和私钥不在本包，也不应进入工单或聊天。
'''
(folder/'IT-HANDOFF.txt').write_text(handoff,encoding='utf-8')
zip_path=out.with_suffix('.zip')
if zip_path.exists():
    raise FileExistsError('Keep existing ZIP; choose a fresh output directory')
with ZipFile(zip_path,'w',ZIP_DEFLATED) as bundle:
    for file in sorted(folder.iterdir()):bundle.write(file,'公司策划候选成员入口/'+file.name)
with ZipFile(zip_path) as bundle:
    if bundle.testzip() is not None or len(bundle.namelist())!=7:
        raise ValueError('Member ZIP integrity or explicit public inventory failed')
report={'status':'PASS','packageFile':zip_path.name,'sha256':hashlib.sha256(zip_path.read_bytes()).hexdigest(),
    'files':[file.name for file in sorted(folder.iterdir())],'publicLeafSha256':digest,'containsCredential':False,
    'projectShortId':project.hex[:8],'roomShortId':room.hex[:8],'verification':'ZIP integrity, explicit public-only inventory; no secret values accepted in generated URL'}
(out/'PACKAGE-CHECK.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print('PASS: public member package created and ZIP integrity verified')
