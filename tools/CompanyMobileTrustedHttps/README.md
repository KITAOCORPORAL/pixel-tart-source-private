# 公司手机入口：受信任的 HTTPS

公司电脑的两个局域网入口使用自签证书。替代入口使用该电脑在原已授权 Tailscale 网络中的 `*.ts.net` 域名和受信任证书。Serve 只接入一个新的回环网关，只转发指定相册和预约的手机请求。原业务服务、相册和预约继续使用原数据。公司内部手机需加入同一网络；普通外部客户入口应由公司控制的 HTTPS 域名和反向代理提供。

本工具用于隔离验收。默认 `interactive: false`，用于只读复核已经验收的相册和预约。新建的独立验收项目才启用 `interactive: true`，允许已受邀手机按产品协议提交。它仍要求请求来自新 HTTPS 域名，并且只允许操作配置中的相册和预约。不要用真实的共享运营数据库测试写入。

## 公司机日常打开

双击摄影师桌面的 **打开手机演示入口**。它也保存在公司机专用运行根的 `private/verified-links/打开手机演示入口.lnk`。打开时会补启动原选片服务、原档期服务和只读桥。窗口分别给出三项状态。再次打开会复用通过身份检查的实例；关闭二维码窗口后，已打开的手机页仍可继续读取。公司机重启后，摄影师再双击一次即可。手机需要连入原来获准的 Tailscale 网络。

窗口在读到受信任 HTTPS 下的业务记录后显示可用的二维码。锁定相册可以只读查看。档期邀请到期时，点击 **为此预约签发新邀请**，即可为原预约生成 48 小时有效的新二维码。旧二维码文件保留在原目录。若签发中断，重新打开同一入口会读取已保存的状态，按窗口提示重试即可。[公司机运行结果与恢复说明](../../docs/validation/company-mobile-original-entry-20261209/REPORT.md)

部署时把本目录的 `launch_demo.py`、`issue_schedule.py`、`trusted_phone.py` 放入本机受保护的 `private/launcher/` 目录。原快捷方式使用有 `psutil`、`qrcode`、Pillow 及 Tk 的 Windows Python 3.11+ 环境运行 `launch_demo.py --config <private>/config.json --profile <private>/launcher-profile.json`。在同一环境加 `--check` 可检查服务与页面；检查可能按需拉起服务。安装新的验收机时，`launcher-profile.json` 中的字段从原项目部署取得。

| 字段 | 取值 |
| --- | --- |
| `selectionRoot`、`scheduleRoot` | 分别包含原 `Data/selection-v1.json` 与 `Data/pixel-tart.db` 的运行根，保留各自的实例标识或所有者文件 |
| `selectionSettings` | 含原实例所有者配置和来源地址的私有 JSON 文件路径 |
| `selectionExe`、`scheduleExe` | 对应两套运行根的已发布服务 EXE 路径 |
| `selectionDllSha256`、`scheduleDllSha256` | 两个 EXE 同名主 DLL 的 SHA-256，可与公司机启动回执核对 |
| `dotnetRoot`、`python` | 本机已有的 .NET 根目录和启动回环桥的 Python 解释器路径 |

`config.json`、邀请文件、授权材料和数据库只保存在原归属的私有目录。下列步骤用于首次配置信任路由。

## 首次接入

1. 在专用运行根下建一个仅当前操作员和系统可读的 `private` 目录，禁用父目录的宽泛权限。把本机的 `config.json` 放在该目录中，保持在仓库外。使用下列字段，替换域名、端口和原邀请文件位置；文件引用的是签发时的完整 HTTPS URL（带 fragment），不是 Safari 清除 fragment 后的地址。

   ```json
   {
     "tailscale": "C:/Program Files/Tailscale/tailscale.exe",
     "node": "authorized-company-node",
     "tailnetSuffix": "authorized-network.ts.net",
     "listenPort": 18448,
     "httpsPort": 8445,
     "selectionPort": 9463,
     "schedulePort": 37761,
     "selectionInviteFile": "E:/PrivateRun/original-selection-invite.txt",
     "scheduleInviteFile": "E:/PrivateRun/original-schedule-invite.txt",
     "interactive": false
   }
   ```

2. 先跑 `probe-bridge`。它用短时回环监听核对真实网页、脚本、两端邀请、JPEG 预览和预约列表，核对其他预约与管理接口被拒。未入网时也能运行。

   ```powershell
   $helper = 'tools/CompanyMobileTrustedHttps/trusted_phone.py'
   $cfg = '<private>/config.json'
   python -B $helper probe-bridge --config $cfg
   ```

3. 由操作员批准公司电脑加入原网络，在 iPhone 上连入同一网络。Tailnet 须允许 HTTPS、MagicDNS 及手机访问专用端口。用 `preflight` 确认当前是已授权的公司节点、证书域名及专用端口。通过后，用独立进程运行 `bridge`；保持该进程在线。下面的端口须与实际配置一致。

   ```powershell
   python -B $helper preflight --config $cfg
   python -B $helper bridge --config $cfg
   ```

4. 在该回环网关就绪后，从另一个终端启用专用 **Serve** 路由；然后核对系统默认信任、证书主机名、正确的两端内容和数据隔离。`verify` 成功前不会生成新邀请。

   ```powershell
   tailscale serve --bg --https=8445 http://127.0.0.1:18448
   python -B $helper verify --config $cfg --write-links
   ```

   两条新链接写入 `private/verified-links/`，继承该目录的权限。换的是 URL 的 origin，原相册/预约和 token 保持完整。不要把 URL 写入 Git 或日志。用 iPhone Safari 打开两条链接，验收标准是无需点击继续，且仍读到原已确认相册和预约，不需要再提交。日后如需让签发端直接生成新域名的邀请，给经授权的新部署设置 `PIXELTART_SELECTION_PUBLIC_BASE_URL` 和 `Schedule:PublicBaseUrl`。

5. 退回时，先确认 `preflight` 仍认出本次专用路由，再执行 `tailscale serve --bg --https=8445 off`。仅关闭本次启动的回环进程。不要用 `serve reset`。

回归：`python -B -m unittest discover -s tools/CompanyMobileTrustedHttps -p test_trusted_phone.py -v`。
