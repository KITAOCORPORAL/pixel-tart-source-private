# Sony A7 IV 公司原片普通桌面交付验收

从归片项目扫描一张已授权的 ILCE-7M4 ARW，打开「筛选编辑当前项目照片」，保存工作文件并经「导入导出 → 导出主变体」导出未调整 TIFF16。复制变体并设为主，在可见的「基础与 HDR 影调」曝光滑杆上把 0 EV 调至 +1 EV，保存并导出全尺寸 TIFF16。正常关闭后，另一个普通 EXE 进程用该项目及工作文件恢复暗室，经同一对话框选择 JPEG 8 位并导出全尺寸成片。

## 复跑

准备一个完整的普通 Release 发布目录、公司已授权的同一原件和新的本地私有验收目录。需要 Windows 交互会话、.NET 10 Windows SDK、Python 3、psutil、Pillow、NumPy、tifffile，以及带 LibRaw 0.22.2 的 rawpy 0.28.0。将以下变量赋为本机路径，在本目录的 PowerShell 中执行。

```powershell
./run.ps1 -Source $authorizedOriginal -Product $ordinaryPublish -Case $newPrivateCase -Dotnet $dotnetExe
python -B ./verify.py $newPrivateCase $ordinaryPublish
```

驱动核对原件 SHA-256，建立独立的运行库、源目录和输出目录。它在未切换至前台的独立 Windows 桌面运行，操纵产品可见 WPF 控件和原生目录/保存对话框。滑杆走 `RangeValuePattern`；此项覆盖输入值读回、配方保存、重开与出片，实体鼠标拖动手感另行验收。首次运行须有权限创建隔离桌面。每一进程沿用 50 ms 目标采样间隔及私有字节、系统峰值工作集各 2 GiB 的内存守卫。

## 证据范围

- `mapped.py` 在两个普通进程存活时分别查询其内存映射，核对 EXE、主程序集、Core、旧 LibRaw 与 Sony 侧载解码器的实际加载路径和 SHA-256。`verify.py` 再次核对发布文件和两组进程记录。
- 校验工作文件、隔离归片库中的项目及来源目录、原片内容散列、目标、两代变体、主变体、本次导出的调整指纹和独立任务 ID。按 sidecar 的输出散列复核磁盘文件。
- 用单独安装的 rawpy/LibRaw 关闭自动旋转并解码原件，按源 EXIF 8 物理逆时针旋转 90°。逐像素对照未调整 TIFF16。该参考与产品 Sony 适配器使用同版 LibRaw，另行核对的是适配器传参、格式转换、方向及导出的完整链路。5120×3584 是压缩 RAW SubIFD，4624×3080 是 LibRaw 默认解码画幅，4096×3072 是 LibRaw 报告的内嵌裁切尺寸。普通原尺寸导出的物理像素为 3080×4624。
- 按行块用独立 NumPy 实现计算 +1 EV 期望值：反解 sRGB 至线性 RGB，以亮度 `Y` 计算增益 `2/(1+Y)`，以 `max(1,R,G,B)` 归一化超色域值，再按 sRGB 转回 16 位。逐个 RGB 分量对比 TIFF16。把全幅解码 JPEG 分别和调色版、未调色版 TIFF 量化到 8 位的像素比较，同时解析真实 ICC、方向和位深。
- `RESULTS.json` 保存发布标识、散列、匿名项目与变体 ID、两项守卫峰值和全幅误差。原图、预览、成片、带私有路径的原始回执及工作库仅留在本地隔离目录。
