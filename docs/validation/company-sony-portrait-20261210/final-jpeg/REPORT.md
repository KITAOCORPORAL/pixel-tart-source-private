# 普通 RAW 最终 JPEG 的整帧内存回归

产品提交 `934d02058fc32ed0edd6f584549b2efd46f248c9`。普通 Release `5d0ca1a9` 的客户确认 JPEG 导出在 33.389 秒触及外部守卫，PID 31212 私有字节 2,169,585,664，峰值工作集 2,168,152,064。`a7m4-acceptance/customer-jpeg-attempt3-STOP.json` 记录了阶段。留下的 197,686,935 字节 `.tmp.rendered.tif` 与选片 B 的 Prepared TIFF 具有相同 SHA-256，旁边的阶段 JPEG 为 0 字节。

独立 STA 进程直接调用该普通 Release 程序集的旧 `StudioQuickExport.Load/Encode` 和修复源码的 `EncodeRawIntermediate`。同一台 Windows 上对两张 TIFF 分别交替运行三轮，每次都启动独立进程。运行修复前后的完整 JPEG 文件散列、Pillow 解码出的全幅 RGB 散列、ICC 字节散列、EXIF 方向 1 及尺寸全部相同。A/B 的成片像素不同。原中间片已物理转正，两份 TIFF 的方向标签都是 1。另对 63×41 RGB48 的八种方向，以及含非恒定 alpha、无 ICC 的两个 TIFF 独立分支作新旧比较，十组 JPEG 均逐字节相同。

| 图像 | 成片尺寸 | 旧版私有峰值中位数 | 修复后私有峰值中位数 | 旧版工作集峰值中位数 | 修复后工作集峰值中位数 |
| --- | --- | ---: | ---: | ---: | ---: |
| A 默认版 | 7028×4688 | 753,414,144 | 20,226,048 | 776,916,992 | 48,533,504 |
| B 客户确认亮版 | 4688×7028 | 753,160,192 | 19,988,480 | 776,888,320 | 48,463,872 |

表中单位为字节，范围仅含无窗口编解码进程。原普通应用的峰值还包括暗室、RAW 主图及其他窗口对象。`results.json` 保存各次 Windows PeakPagefileUsage 和 PeakWorkingSetSize、两张照片身份、客户版本及输出散列。保留现有质量 95、sRGB、方向规范化和 WIC 量化顺序；仅普通 RAW 的精确 sRGB 三通道 RGB48 TIFF 允许直接拉取编码。

在 Windows 上使用 .NET 10 Windows Desktop SDK、Python 3.11+、Pillow、psutil。`$oldProduct` 指向原 `candidate-5d0ca1a9-release` 目录，`$stopped` 指向现场中间 TIFF，`$a` 和 `$b` 指向同一轮两份带 `.kitao-export.json` 的 Prepared TIFF。输出目录须为新目录。

```powershell
python -B replay.py --sdk $sdk --product $oldProduct --output $newDirectory --stopped-tiff $stopped $a $b
```
