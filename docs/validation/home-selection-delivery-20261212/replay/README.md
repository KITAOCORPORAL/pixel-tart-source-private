# Windows 送选与交付复跑

需要已登录且支持 WPF 的 Windows、PowerShell 7、.NET 10 SDK 和带 Pillow、psutil 的 Python 3.11+。用独立运行根和两张获准本地测试、内容不同的 RAW。普通版与服务各发布到独立目录。以下命令在仓库根执行，构建时只为普通 Release 补入提交号。不要将原片、成片、服务数据、邀请、日志和工作文件放进仓库。

```powershell
$root = '<本机独立运行根>'
$python = '<环境的 python.exe>'
$photoA = '<横片 A 的完整路径，ARW 或 CR3>'
$photoB = '<B 的完整路径，ARW>'
$replay = 'docs/validation/home-selection-delivery-20261212/replay'
$desktop = "$root/ordinary-published"
$service = "$root/selection-service"
dotnet publish src/RAWSelectionAssistant/RAWSelectionAssistant.csproj -c Release -r win-x64 --self-contained true -p:IncludeSourceRevisionInInformationalVersion=true -o $desktop
dotnet publish src/PixelTart.SelectionApi.Server/PixelTart.SelectionApi.Server.csproj -c Release -r win-x64 --self-contained true -p:IncludeSourceRevisionInInformationalVersion=true -o $service
& "$replay/run.ps1" -Case "$root/confirmed" -PhotoA $photoA -PhotoB $photoB -ProductDir $desktop -ServiceDir $service -Python $python -Delivery
```

[run.ps1](run.ps1) 要求全新的 `Case` 及同级 `<Case>-tools`，只复制两份独立原片到 A、B 子目录，保留扩展名，统一文件名主体为 `FRAME`。驱动在单独的非输入桌面运行正常光镜窗口，既有桌面不切换。服务在随机回环端口运行，当前用户 DPAPI 保护的启动凭证仅保存在本机。程序通过窗口完成来源扫描、项目保存、调色、发送、上传、发布和导出。驱动只对自己启动的普通进程采样，保留原有私有字节和峰值工作集各 2 GiB 的保护。

不传 `-Delivery` 时，客户侧只读取两张公开预览并验证身份，程序退出后不再使用邀请。传入 `-Delivery` 时，只在本轮新建的隔离相册调用公开客户接口勾选并确认 B，回读服务器锁定，随后在普通桌面点击刷新、交付结果和同步归片。关闭并重开整个 EXE 后，先检查 A 勾选、B 未勾选，再导出客户版和手选 A。单独勾 B 做暗主对照，最后恢复仅勾 A。成功的案例可用[双击入口脚本](../entry/README.md)安装到桌面。没有自动打开浏览器、网页预览或资源管理器的步骤。

## 计时与独立核验

[SelectionObserver.cs](SelectionObserver.cs) 通过只读启动钩子记录 WPF 点击、按钮状态、发布进度和两个本地预览就绪事件。使用 Windows QPC 对齐 .NET `Stopwatch` 和 Python `perf_counter_ns()`，无效顺序、缺事件、进程身份不符、跨轮图像变化均拒绝生成比较结论。`MEASUREMENT.json` 为单次现场的测量回执。交替执行旧、新包时，沿用相同工具、服务和原片，每次使用新目录。按实际运行次序传入完整的旧、新配对。

```powershell
& $python -B "$replay/compare.py" "$root/before02" "$root/after01" "$root/before03" "$root/after02" "$root/before04" "$root/after03" --output "$root/TIMINGS.json"
& $python -B "$replay/verify_delivery.py" "$root/confirmed" "$root/second-read.json"
& $python -B "$replay/test_customer.py"
```

- [customer_http.py](customer_http.py) 独立请求 HTML、脚本、样式、相册、图片列表和真实 JPEG。它拒绝跨来源请求、系统代理和重定向。`browser.json` 是沿用的驱动文件名，其中 `browser=null`、`productUIConfirmation=false`、`transport=public-http`。客户首图仅量到下载及 Python RGB 解码，后续本机哈希和全幅图对照不计入。`test_customer.py` 用模拟数据做接口工具自检。
- [compare.py](compare.py) 核对单一相册、原片、发布全幅图、上传用代理、服务生成的预览、独立 B 亮版和运行映像。计算每次从送选到首张 JPEG 解码的总时长，扣去上传可用至点击、发布可用至点击、链接可用至发出客户请求这三段间隔，再取各版中位数。`humanWaitMs` 和 `browserPaintMs` 保留空值。
- [verify_delivery.py](verify_delivery.py) 核对项目数据库、发送前后及重启工作文件、控件标记、客户回执、服务、本地工作区和归档。归档仅有相册、确认时间及逐图选择。锁定状态、版本和修订从客户回执、服务和本地工作区读取。逐一校验 `approved-control`、`current-main`、`first`、`second`、`a-control`、`reopen-main` 的独立任务、文件、源和编辑版本，按原生 16 位 RGB 扫描全部 TIFF 条带，检查尺寸、方向、ICC 和像素摘要。三个普通进程须正常退出且内存回执与采样匹配。

公司机使用其本机有权访问的原片，B 换成实际的 Sony Lossless Compressed RAW 2 竖片，A 使用另一张常规 Bayer。核查新包确实加载目标解码库、输出旋正尺寸及六张成片。客户网页需在新的未锁定相册另测，由操作人自己在系统 Chrome 中打开产品提供的受保护链接。录制客户操作与画面，分别记录点击、上传、发布、打开链接和第一张实际显示的照片，确认 B 后回到光镜继续。不要在报告中粘贴受保护的链接或原片。
