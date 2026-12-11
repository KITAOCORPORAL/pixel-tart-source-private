# 曝光滑杆上的 sRGB 裁切预览

在暗室「调整 → 曝光」把指针移到曝光滑杆，或用键盘聚焦滑杆，按住 Alt。亮端用红、绿、蓝或相应的加色组合显示，暗端用对应通道的条纹显示。松开 Alt，或在按住时切换到其他窗口，立即回到照片。

在普通自包含 `d28795e4` 中，通过可见的归片控件索引一张烛光人像，保存 +3.00 EV 主变体并导出 JPEG，正常退出。第二个普通进程重开同一项目，用原滑杆接收 Windows 定向 Alt 按下、松开和再次按下，保持按键时打开真实导出窗口核验失焦。观察器只读取现有 WPF 绘图、活动窗口和输入事件。两个进程正常退出。实际图像区 932×698，每次捕获的取景位置一致。额头固定范围里的 1,914 个显示像素中，1,545 个出现明显红通道亮端告警。松手和失焦后的完整画布 RGB 均与普通画布相同。查看前、重开查看后的两次正常 JPEG 导出，文件、960×720 解码 RGB、ICC、编辑版本与配方指纹均相同。[普通画面](normal.png) · [按住 Alt](warning.png) · [松手恢复](restored.png) · [数值回执](RESULTS.json)

使用 MSVC 隔离编译固定 darktable 与 RawTherapee 源码中的亮端判定表达式。在同一 sRGB 输入和显式白端阈值下比较，固定照片的独立 +3 EV 计算有 54,581 个像素触及亮端，darktable 浮点判定与逐通道检查在全部 691,200 个像素上一致。先量化到 8 位再执行 RawTherapee 的通道阈值会多标 537 个像素。这里运行的是比较表达式与固定输入，两个外部桌面程序没有参与此次交付。[上游文件、许可、使用域与人像署名](NODE_COMPARISON.md) · [上游数值](UPSTREAM.json)

```powershell
./run.ps1 -Case $newCase -Product $publishedDirectory -Portrait $authorizedPortrait -Sdk $dotnet10
python -B ./verify.py $newCase "$newCase/RESULTS.json"
# 在 Visual Studio x64 Native Tools 环境中复跑两个上游亮端判断。
python -B ./compare_upstream.py $newLocalDirectory $authorizedPortrait "$newCase/UPSTREAM.json"
```

三幅摄影衍生截图均为 John Englart，*Earthhour 2015 candlelight self-portrait*，CC BY-SA 2.0。变化为光镜曝光预览、临时通道标色和适合窗口缩放。[作品](https://commons.wikimedia.org/wiki/File:Earthhour_2015_candlelight_self-portrait_(16979770399).jpg) · [许可](https://creativecommons.org/licenses/by-sa/2.0/)
