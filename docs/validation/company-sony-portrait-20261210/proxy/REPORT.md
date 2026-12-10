# 送选 TIFF 生成 JPEG 代理的内存回归

普通程序 `bc9c7bc3366b83ada0edb3120f897ec4776c0353` 的 `a7m4-proxy-profile` 中，两张 197,686,935 字节的 Prepared TIFF 均有完成回执。选片工作区只持久化了竖片，状态 Queued、ProxyJpegPath 为空，代理暂存文件为 0 字节。普通进程在 publish selected ARW edits 阶段由原守卫停止，private bytes 为 2,236,166,144。现场没有分配栈。

无窗口 Windows x64 STA 回放将同两份真实 TIFF 分别交给基线和当前工作树的 `WpfSelectionProxyRenderer.RenderJpegAsync`。每张、每版各启三个进程，按版本交替运行。完整 RGB48、嵌入 ICC、现有方向与色彩转换、WIC 重采样、2560 长边和 JPEG 质量 85 参与实际转码。Pillow 独立解码完整输出，逐张比较 JPEG 和 RGB 字节的 SHA-256。`results.json` 保存各次独立进程的 Windows PeakPagefileUsage、代理尺寸、散列和来源版本。正常结束及损坏 TIFF 解码失败后，程序均在同进程中立即独占打开输入文件，验证释放。

| 中间片 | 代理尺寸 | 基线峰值中位数字节 | 修复后中位数字节 | 减少字节 |
| --- | --- | ---: | ---: | ---: |
| A 默认版，7028×4688 | 2560×1708 | 210,272,256 | 12,189,696 | 198,082,560 |
| B 纹理亮版，4688×7028，曝光 +1.25 EV | 1708×2560 | 209,874,944 | 11,411,456 | 198,463,488 |

两张各自的六个输出均有相同 JPEG 与 RGB 散列，两张之间的像素散列不同。TIFF 采用 `BitmapCacheOption.None`，输入流由渲染方法持有到编码结束。该比较定位了可独立消除的一次全尺寸缓存。普通窗口越过原停止点仍需在整程序运行中核对。

在 Windows 上使用带 Windows Desktop 的 .NET 10 SDK、匹配基线的普通产品目录、Python 3.11+、Pillow 和 psutil。传入上述两份 TIFF 或形状对应、带 ICC 与同名 `.kitao-export.json` 回执的 RGB48 文件。输出目录须为新目录。

```powershell
python -B replay.py --sdk $sdk --product $productDir --output $newDirectory $preparedA $preparedB
```
