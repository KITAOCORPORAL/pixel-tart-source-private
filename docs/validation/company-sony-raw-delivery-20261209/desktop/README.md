# 普通 Windows 归片与 RAW 暗室回放

从空运行根启动完整光镜。回放用普通窗口中的 Ctrl+N 新建并命名项目，经「添加照片来源目录 → 扫描照片文件 → 筛选编辑当前项目照片」载入仅含两张 `FRAME.ARW` 的来源目录。前置工作只复制两张原片；独立解码的 PNG 放在来源目录外供客户页身份比对。工作文件、项目、相册、变体、星级、选中状态均由运行中的产品生成。每次运行使用自己的选片服务、随机回环端口和所有者密钥。

`full07` 是桌面演示项目。首个进程在胶片条用两张各自的缩略图按钮激活照片，点四星或五星并保存。关闭整个进程后才重新打开文件。第二次启动选中 B，点「复制 F3」，重命名并设主；曝光滑杆从 0 调为 +1.25 EV。B 的窗口预览、送选栅格和最终 TIFF 由不同层分别读取。两台 Sony 的像素尺寸与输出比例不同，两张同名照片全程按源摘要、工作文件目标 ID、变体 ID 及在线相册图片 ID 关联。直接归片导入的素材库 ID 与资产 ID 为空。

## 运行与证据

- 首张可操作图由 WPF 保留绘图中真实图层像素以及可见启用的胶片条星级控件共同判定。`scanToObservedFrameMs` 从请求扫描到首张绘图观察记录落盘，`editToObservedFrameMs` 从请求筛选编辑计时。驱动另记实际完成 UI 状态检查的时间。轮询记录是上界；这些数字涵盖自动化与窗口调度。
- 原版 `18ec6035` 的扫描栏实际读到「JPG 0，RAW 2」，随后拒绝在暗室编辑。修复版 `f6487cc5` 能进入、分别打星、保存重开、调亮 B；正常主导出 A、正常主导出 B 以及从窗口直接发送两张当前编辑，分别被原私有字节 2 GiB 守卫停止。[旧版拒绝](BASELINE.json) · [A 导出停点](INITIAL_RAW_EXPORT_STOP.json) · [B 导出和直接送选停点](RAW_PUBLISH_AND_MAIN_STOP.json)
- 完整 `c50a9ed4` 默认包在 `full07` 成功走到浏览器确认与最后交付。首轮复制暗主时 UI Automation 树正在刷新，已发布锁定的相册与工作文件无异常。修正驱动后重开原工作文件，从该保存的副本继续；该次和再次重开的两次导出进程均正常退出。尾段保留只手勾 A、B 暗主为活动、客户确认为亮 B，且打开的是原完整项目。核对第一个进程的原片尺寸、首帧时间、两张评级、同一 B 亮版编辑的试验见本目录回执。[full07 上半段](FULL07_UPPER.json) · [最终确认与原生 TIFF 栅格](../delivery/RESULTS.json)
- `full07` 的旧观察器在后续进程重新消费了上次请求。核对沿用调色当下独立写入的六组前后 RGB 和原始几何，不使用被覆盖的旧亮帧文件。六处 RGB8 与正常亮、暗主 TIFF 同位置的平均绝对差分别为 6.78 和 60.78。当前观察器按唯一请求号另存文件、拒绝覆盖，驱动在截图时将完整前后帧一并固定到 `brightness.json`。全精度 TIFF 栅格一致性由独立验证器另作核对。

## 独立全流程复跑 full08

同一源码 `c50a9ed4` 从新目录、新项目和新相册完整重跑，四个普通进程均正常退出。扫描到首图绘制 11.205 秒，从请求编辑到首图为 7.707 秒；在可见星级控件完成额外读取时，两段累计时间分别为 15.427、11.929 秒。A 为四星，B 为五星，重开后保存的同一 B 从原片变为 +1.25 EV 调整结果，在编辑当时冻结了两张完整 WPF 快照。选片代理在浏览器解码并只确认 B。主导出为 −1.50 EV 的 B，首次、重开以及最后仅手选 A 时的三份客户成片都为确认的亮 B。A 的普通成片与 A 的送选图全精度一致。七个 TIFF16 均独立解码。整套运行最高私有字节 2,122,248,192，最高系统峰值工作集 2,001,268,736；两个 2 GiB 守卫均未触发。桌面演示仍使用 full07 项目。[首图及调色](FULL08_UPPER.json) · [七份 TIFF、相册与进程身份](FULL08_DELIVERY.json)

## 复跑命令

需要 Windows、.NET 10 Windows Desktop SDK、Chrome、Python/Pillow、Playwright。`Root` 必须为未使用的目录；`Sources` 需要含 `A/FRAME.ARW`、`B/FRAME.ARW` 和两份仅供独立核对的 `A-decoded.png`、`B-decoded.png`。传入配套服务的完整 EXE 路径。受保护根中的 `private/service-owner.dpapi` 使用 Windows CurrentUser，端口和实例 ID 另存 `private/service-profile.json`。独立验证驱动只在专用桌面发送窗口输入或消息。窗口使用两项 2 GiB 内存守卫；各阶段持续采样至进程退出。

```powershell
./run.ps1 -Root $newCase -Product $package -Sources $inputs -Service $server -Sdk $dotnet
./manual_tail.ps1 -Case $newCase -Product $package -Sdk $dotnet -Mode manual-tail
python -B ./verify_upper.py $newCase $upperReceipt
python -B ../delivery/verify.py $newCase $deliveryReceipt
```

`-Phase fresh` 可只执行扫描至正常关闭；`-Phase grade` 留下重开后的可见亮版；`-Phase prepare` 直接点正常送选，适合独立验证两张原片的准备阶段。`-Mode continue-confirmed` 只用于本机已经保存 `browser.json`、`after-confirm.json` 且仍带同一客户确认的项目，直接从该项目进入改主与导出阶段，不再次签发或确认相册。每次执行前核对目标源码与公司包身份。[分割观察器](observer/StartupHook.cs) · [亮版与星级核验](verify_upper.py)

## A7 IV PV8 客户交付复跑

用同一对已验证的 A7 IV Bayer 横竖片，将上面的命令改为 `-Phase pv8-delivery`。重开后在 B 上经「文件与编辑操作 → 新建线性变体 · PV8…」选择默认的线性 ProPhoto D50，再用曝光控件调到 +1.25 EV。若创建成功，驱动继续以原有可见控件送选、接收浏览器确认、创建 −1.50 EV 暗主版本并两次导出。

同一 NTFS 卷上可以加 `-HardLinkIsolatedRawCopies` 复用授权的隔离样片副本。此选项对两个 RAW 建立硬链接，输入和链接共享文件内容。目标目录须为新目录。`grade-STOP.json` 记录内存守卫的首个停点。完整交付后，运行 `../delivery/verify.py` 检查配方、照片身份、客户冻结版本、工作域、全尺寸成片和解码像素。`verify_upper.py` 用于旧调色路径的首帧观测。

在本目录启动独立 PowerShell 进程。先将 `$release` 指向带有 `package.json` 和 `unpacked` 的发行目录，`$inputs` 指向上文列出的授权隔离副本，`$newCase` 指向尚未创建的本地目录，`$dotnet` 指向 SDK 的 dotnet.exe。Python 搜索路径需能导入 Pillow、Playwright、NumPy 和 tifffile。Chrome 使用默认安装路径，其他位置用 `-Chrome` 指明。验证器自行在随机回环端口启动配套服务。

```powershell
$package = Join-Path $release "unpacked/GuangJing-x64"
$server = Join-Path $release "unpacked/service/PixelTart.SelectionApi.Server.exe"
$env:SONY_COMPOSITION = "1"
./run.ps1 -Root $newCase -Product $package -Sources $inputs -Service $server -Sdk $dotnet -Phase pv8-delivery
python -B ../delivery/verify.py $newCase "$newCase/DELIVERY.json"
./manual_tail.ps1 -Case $newCase -Product $package -Sdk $dotnet -Mode manual-tail
python -B ../delivery/verify.py $newCase "$newCase/DELIVERY-WITH-MANUAL.json"
./manual_tail.ps1 -Case $newCase -Product $package -Sdk $dotnet -Mode customer-jpeg
```

每一步均需正常退出。保留失败目录，另取空目录重跑。此脚本针对这对照片和固定项目格式。客户 JPEG 的任务、冻结配方和两份 TIFF 的独立解码误差由 [RC7 交付核验器](../../../architecture/rc7-company/evidence/sony-library/verify-release.py) 另行核对。
