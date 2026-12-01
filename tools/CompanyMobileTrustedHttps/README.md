# 公司手机入口：受信任的 HTTPS

公司电脑的两个局域网入口使用自签证书。替代入口使用该电脑在原已授权 Tailscale 网络中的 `*.ts.net` 域名和受信任证书。Serve 只接入一个新的回环网关，只转发指定相册和预约的手机请求。原业务服务、相册和预约继续使用原数据。公司内部手机需加入同一网络；普通外部客户入口应由公司控制的 HTTPS 域名和反向代理提供。

本工具用于隔离验收。默认 `interactive: false`，用于只读复核已经验收的相册和预约。新建的独立验收项目才启用 `interactive: true`，允许已受邀手机按产品协议提交。它仍要求请求来自新 HTTPS 域名，并且只允许操作配置中的相册和预约。不要用真实的共享运营数据库测试写入。

## 接续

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
