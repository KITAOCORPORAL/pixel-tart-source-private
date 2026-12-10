# 局域网候选部署与笔记本入口

这里的工具只管理独立候选。成员包只有房间基础地址、公开证书、核验脚本和交接说明；它不含邀请、身份、私钥或 A 的配置，不要求 B 访问 GitHub 或拥有 A 的盘符。

## A 端服务

部署器将候选 Release 放入新的交付目录，并把现有隔离副本复制到 `qa-private/host-data`。复制时跳过运行锁；复制前后的持久化文件摘要必须相同。A 保留 `qa-private/lan-private.json`，登记本次服务 `purpose` 为 `planning-field-laptop-lan-candidate`、`port`、`lan`、`localBase`、`publicBase`、`dotnet`、`service`、`data`、`certificate`、`publicCertificate`、`controlSecretFile`、`destinationId`、`identity`、`room` 和 `arguments`。目的地、项目、文档及房间继续按真实保存记录取值，不写死在公开启动器里。

`manage_host.ps1 -Delivery <交付目录> -Action Status|Start|Stop|OpenOwner|OpenMember|OpenOwnerBound` 核对运行路径、进程创建时间及当前配置，只起停自己保存的实例。服务只绑定回环和指定有线 IPv4，不使用任意地址或旧端口。端口占用、进程身份、服务健康、项目、文档或房间不符时停止报错，不结束其他进程。停止和恢复不会重新发布房间。

`OpenOwner` 从本机发布控制接口取得正常短期负责人票据；`OpenMember` 只开无凭据房间加入页。两个入口都使用普通 Edge 独立配置，保持系统默认 TLS 校验，不添加忽略证书、公钥例外或继续访问。负责人校验链路在控制程序内比对预先批准的公开叶指纹及名称，但这不能代替 Edge 或 B 的默认信任验收。私钥路径和控制秘密留在 A，不打包。

A 的普通 Edge 若停在默认链校验，可使用仅用于当前隔离候选的 `OpenOwnerBound`。它先核对同一服务、项目、文档和房间，随后仅向回环 owner URL 打开 A 专用 Chrome 独立配置，并设置该证书公开密钥的精确 SPKI 绑定。绑定值由已核对的公开叶证书计算并留在 A 私有配置中；不改变系统信任或 B 的普通 Edge。这个入口让 A 能在候选正常产品页签发本人邀请、读回保存，不能当作 A 或 B 的默认证书验收通过。B 的可传包绝不包含此入口或绑定参数。

## 生成可转发 ZIP

用仓库外私有 JSON 提供 `memberBaseUrl`、`roomId`、`projectId`、`publicCertificate`、`certificateSha256`、`projectTitle` 和 `isolationLabel`，执行：

```powershell
python tools/PlanningReview/LanCandidate/build_member_package.py --config <A本地配置> --output <全新输出目录>
```

生成器要求 HTTPS、私有非回环 IPv4、准确房间路径、空查询和片段、正确公开证书摘要。它只写七份公开文件和 ZIP，不读取或生成邀请、不加入房间、不修改系统信任或网络。先把 ZIP 解压到干净目录，核对每份字节、文本引用和公开清单，再传 B。

## B 的首次操作与证据边界

B 连接公司 Wi-Fi，解压 ZIP，以普通 Edge 打开「公司策划候选成员入口/打开团队策划候选.html」。看到无警告加入页后，由 A 负责人在该候选的「项目成员」为 B 本人签发邀请，私下交付。不能把合成 QA 席位或 A 负责人身份装进 ZIP 给 B。

遇证书警告时不继续、不填任何码。运行同目录 `核验连接.ps1`，它先连 TCP，再用默认 SslStream 策略检验名称和证书链，最后以无例外 curl 请求页面。任何链或名称错误都会使默认握手失败。记录第一处实际失败，交给 A 或 IT 按既有授权处理。脚本没有证书导入或放行规则。

同一公开证书曾随旧包交付，不说明今天 B 的信任库或 Wi-Fi 已通过。A 能连接自己的 LAN 地址、显式绑定证书的受控诊断或同机双角色保存，都不能代填实体 B 普通 Edge 的验收。
