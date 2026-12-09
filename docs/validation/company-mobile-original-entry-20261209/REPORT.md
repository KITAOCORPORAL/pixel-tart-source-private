# 公司机手机演示入口恢复

公司机摄影师桌面双击 **打开手机演示入口**。原客户选片页已恢复，原手机档期页能打开，但原设备邀请已于 **2026-12-03 02:08 UTC** 到期。Chrome 在原档期页显示“手机档期授权已过期，请重新授权”。正式预约保留于 **2026 年 12 月 2 日 14:15–15:00（UTC+08），r2**。本轮回执采用 UTC，日期为 12 月 9 日。

## 502 和启动入口

开始前 fetch 并核对了选片 `d02d0f0c`、手机 `13ae3b6a`、暗室 `89f4293e` 及各自上游。三条分支的已审点都是该次 fetch 的远端分支头，各自工作树当时干净。选片分支的 `docs/validation/company-confirmed-edit-20261208/DEVICE_READINESS.json` 记录了两个原链接曾同时返回 502。本轮重查，原专用 HTTPS 路由仍指向配置好的回环桥，选片、档期和桥三个端口都无监听。旧快捷方式执行 `present_mobile_links.pyw`，只会将先前保存的私有链接画成二维码。没有记录能确定上一次停进程的操作者和原因。

原选片服务是 `PixelTart.SelectionApi.Server.exe`，使用原 `desktop-service-state` 运行根内的 `service-instance.id`、`Data/selection-v1.json` 和预览。原档期服务是 `Guangjing.Schedule.Server.exe`，使用原 `human` 运行根的 `Data/pixel-tart.db` 及其所有者文件。第三个进程运行 `trusted_phone.py bridge`，只在回环监听；已有 Tailscale Serve 在原域名和专用端口终止 TLS。三个本机进程按需运行，公司机的原部署配置保存在本机受保护的 `private/` 中。[原可信入口说明](../company-mobile-trusted-https-20261201/LOCAL_PRESENTATION.md) · [部署字段](../../../tools/CompanyMobileTrustedHttps/README.md)

已在原位置修好 `private/verified-links/打开手机演示入口.lnk`，并在摄影师桌面放置相同字节的快捷方式。启动器校验构建、运行根、端口的监听地址和进程身份，复用正确的实例，启动缺失的实例；占用端口的其他进程会得到对应组件的错误提示。再次打开复用二维码窗口。关掉二维码窗口后，三个服务继续运行。结束选片或档期服务影响对应业务，结束桥会影响两个 HTTPS 页面，下次打开入口会补启动。没有安装 Windows 自启任务。[启动回执](LAUNCH_RESULTS.json) · [桌面快捷方式和原库](ORIGINAL_STORE.json)

部署最终版本时只重启了本次专用只读桥，两个业务服务的 PID 和创建时间均与初次恢复时一致。再次从 Windows Shell 连开原快捷方式两次，首开显示新窗口，第二次复用同一窗口。选片二维码与档期签发按钮均已实际显示，两次打开产生的所有者签发请求数为 0。原二维码、邀请、路由、预约和变更记录逐项核对。最后用有窗 Chrome 重读最终部署后的两个原 HTTPS 页面，读到了原相册和档期过期信息，写入请求为 0。[正式部署和双开回执](FORMAL_DEPLOYMENT.json) · [最终有窗浏览器回执](DEPLOYED_BROWSER.json)

## 从原链接读到的业务

| 检查层 | 客户选片 | 原档期邀请 |
| --- | --- | --- |
| 服务本机、只读桥、原受信 HTTPS | 同一相册、同一确认记录、v1/r5；两张原预览的摘要逐张一致，只有 B 被选中 | 会话和原预约各返回 `401 DeviceExpired` |
| 普通桌面 Chrome，原链接 | 显示已确认并锁定；两张图片均已解码，B 勾选、A 未选，确认按钮禁用 | HTML 200，页面显示授权已过期，预约详情隐藏 |
| 原档期数据库，以只读连接查询 | — | 一条预约、两条变更回执、一个已到期设备授权；原预约时间与 r2 均保留 |
| 独立数据库副本，正式所有者接口签发临时设备授权 | — | Chrome 显示同一预约的日期、起止时间和 r2，过期的原授权仍被拒绝 |

只读浏览器使用临时上下文、系统 TLS 信任和同源 GET/HEAD。除首轮无头 Chrome 外，又在独立 Windows 桌面用已安装的 **有窗 Chrome 158** 打开两个原 HTTPS 页面，核实了浏览器 PID 和可见顶层窗口。原选片页读取 7 次、原档期页读取 4 次，写入请求均为 0。核对了原链接的完整后缀，认证后又逐张核对确认记录、图片身份与预览摘要。原页访问前后的预约和选片业务记录一致。副本的有窗 Chrome 经其独立回环端口读到预约，见下列各自回执。[原页有窗验收](HEADED_ORIGINAL.json) · [副本有窗验收](HEADED_COPY.json) · [原邀三层首轮回执](BUSINESS_RESULTS.json) · [副本首轮回执](COPY_BROWSER.json)

独立副本还分别停止过选片、档期、桥各一次。每次只人为占用被停止项的副本端口，检查错误归属、其余两项的 PID/启动时间及业务状态，再释放测试占用，从入口补启动该项。三轮后副本的选片数据、实例、预约与签发记录核对一致。[重开回执](LAUNCH_RESULTS.json) · [副本回归](../../../tools/CompanyMobileTrustedHttps/test_isolated_restart.py)

## 过期后的一个操作

需要在手机读原预约时，在桌面展示窗的“手机档期”区点击 **为此预约签发新邀请**。按钮会通过本机档期服务的所有者接口为同一预约创建 48 小时的新设备邀请，验证预约身份后显示新二维码。打开或关闭窗口都不会签发。原邀请文件和原二维码内容保留在本机；到期凭据继续失效。新凭据与恢复操作记录只保存在已核准权限的本机私有目录。[签发与重试](../../../tools/CompanyMobileTrustedHttps/issue_schedule.py)

副本测试使用独立数据库、本机档期服务、只读桥、展示窗的实际按钮和有窗 Chrome。产品服务已写入签发记录时中断首次回执，再点同一按钮，沿用同一操作 ID，最终只增加一项设备授权。成功后重试没有再次签发，旧授权返回 401，新二维码打开同一预约 **r2、14:15–15:00**。选片结果、预约及其变更记录与三项服务进程身份均保持一致。副本通过自身回环端口验证；公司正式受信 HTTPS 的实测仍为上表的原邀请状态。正式库未执行签发。[按钮和重试回执](NEW_INVITATION_COPY.json) · [复跑脚本](../../../tools/CompanyMobileTrustedHttps/test_new_invitation.py)

另有一项自动回归覆盖签发响应中断、网络校验失败和待完成授权跨有效期的情形。其余五项既有桥回归全部通过。验收结束后四组副本的 12 个专用端口均已释放。[过期待完成操作回归](../../../tools/CompanyMobileTrustedHttps/test_issue_schedule.py)

## 设备

本次公司网络可见的一个 iOS 对端离线。Windows 未检测到已连接的 iPhone、A7M4 或已知 Sony 传输程序。iPhone Safari 逐页只读签收和 A7M4 实体快门到正确项目仍待现场条件就绪。本轮没有跑文件模拟。12 月 1 日的真机旧记录保留原日期。[本次设备复核](DEVICE_READINESS.json) · [原现场记录](../company-mobile-trusted-https-20261201/REPORT.md)

## 重跑有窗浏览器验收

在手机分支的工作树运行下列 PowerShell。`$python` 指向已装 Playwright 的 Windows Python，`$chrome` 指向普通 Chrome EXE，输出文件取尚未使用的新路径。`$config` 为原 `private/config.json`，`$database` 为原档期库，`$confirmation` 为原选片 `HUMAN_RECEIPT.json`。`$desktopRunner` 使用选片分支 `d02d0f0c` 中的 `docs/validation/company-confirmed-edit-20261208/replay/desktop.py`。它创建独立桌面，不切换操作员的输入桌面。

```powershell
$reader = (Resolve-Path 'tools/CompanyMobileTrustedHttps/verify_original_pages.py').Path
& $python -B $desktopRunner --cwd (Get-Location).Path -- $python -B $reader --headed --config $config --database $database --confirmation $confirmation --chrome $chrome --output $newReceipt
```
