# 肤色工具专项

RC6 的肤色节点接收 sRGB 编码 float32，像素内部转为 OKLab，输出为经过 sRGB 色域映射的 float32。用户界面允许调整范围中心、色相范围、羽化、目标 Hue/Chroma/Lightness 和三种均匀度。阴影、近中性和高光按代码中的固定权重保护。取样、保护端点与专业节点空间蒙版的对应关系列在下方。[工具参数](../../../src/RAWSelectionAssistant.Core/Services/Projects/ColorStudioToolCatalog.cs) · [现有处理器](../../../src/RAWSelectionAssistant.Core/Services/Projects/ColorStudioToolProcessor.cs)

独立探针调用版本 6d133e2822490decfa6683c59e8288187ea2ae15 的实发 Core，运行 8 块授权照片局部，每块 13 个条件。输入包含肩部肤色、肤色与头发边界、暖光纹理、日落渐变、烛光额头与暗部，以及 A7 IV 导出局部。8 个零调整条件的浮点像素完全相同。ΔE00 使用随包 Little CMS，以 sRGB→XYZ D65→Bradford D50→Lab 测量。纹理指标为 OKLab L 与 σ=1.5 px 高斯结果差的 RMS，涵盖图像纹理、边缘和噪声。[104 项逐次结果](evidence/c1/measurements.json)

| 工具 | 肩部肤色 ΔE00 中位 | 头发边界 ΔE00 中位 | 实测 |
| --- | ---: | ---: | --- |
| Exposure +2 EV | 9.3423 | 15.3439 | 同一批有效色彩像素的 OKLab 色相变化 P95 小于 0.00001°。高光红通道到端点增加 |
| Highlights −70 | 0.1274 | 0 | 肩部红通道到端点的像素 46,359→2,725。头发边界局部的色差多为低值 |
| Shadows +70 | 0.3364 | 3.2308 | 边界暗部比肩部变化更明显 |
| Relative WB +28/−10 | 2.0661 | 1.9786 | 显示域相对冷暖。输出没有相机 Kelvin 标定 |
| Saturation +50 | 5.7109 | 5.2124 | 肩部红通道到端点 46,359→52,063。色度增加时选择更低强度可避开部分端点 |
| Hue Uniformity 70 | 5.7751 | 4.0177 | 双局部的 OKLab L 高频 RMS 约保持 100% |
| Chroma Uniformity 70 | 1.0537 | 3.2589 | 双局部的 OKLab L 高频 RMS 约保持 100% |
| Lightness Uniformity 70 | 6.2724 | 8.8160 | 肩部明度高通 RMS 为输入的 53.82%，边界为 119.07% |
| H/C/L Uniformity 70 | 10.0174 | 11.3711 | 三轴共同向固定目标收敛，边界的明暗过渡变化可见 |

烛光额头 60×34 局部在 +2 EV 时新增 1,035 个红通道到端点的像素。在未加曝光的同一局部，Highlights −70 改动 0 像素。两个结果分别来自单工具，后者阈值以输入线性亮度为权重，不能反推对前者已裁切结果的恢复能力。额头的中亮度有效肤色样本 2017 个，Hue Uniformity 70 将与目标色相差的中位数 7.47° 降至 2.24°。单独明度均匀度 70 将同块明度高通 RMS 降至原来的 30.16%，P95 目标明度差 0.293→0.088。固定高强度明度均匀化会压平此块细小明暗，独立 Hue/Chroma 能保留该指标。保留实拍 100% 原像素裁框的前后 PNG，位置为公司研究目录 skin-02。照片 John Englart，CC BY-SA 2.0。[作品与许可](https://commons.wikimedia.org/wiki/File:Earthhour_2015_candlelight_self-portrait_(16979770399).jpg)

| 肤色功能 | RC6 核对 |
| --- | --- |
| 色相、色度、明度均匀度 | 已有三轴独立参数。与肤色实际响应逐轴比较通过 |
| 目标、范围和边界 | 手动目标数值和角度范围已接产品。平滑权重以 Hue、Chroma、L 为输入。源码检索没有发现取样写入 SkinTone 的目标三轴绑定 |
| 高光、阴影保护 | 已有固定亮度权重。暂无独立量程滑杆或分区取样校准 |
| 局部蒙版 | 通过已有专业节点合成契约组合。肤色本身根据颜色而非空间身份计算，同色布料亦可入选。此次像素探针直接调用节点处理器，蒙版的正常界面回归归专业节点专项 |

与 Capture One 的操作对照以官方公开资料为准。darktable colorbalancergb.c、colorzones.c 独立区分感知亮度、色相与色度，ART 按区域蒙版选择颜色变换和 LUT，RawTherapee 在曲线工具有自己的色相及肤色保护定义。三者可作下一轮的定向参考，对应的固定源码和许可证随报告可复核。现有测量足以确定高强度明度收敛的副作用，尚无相机或肤色替代数学的双参考和摄影师选择证据。[官方肤色说明](https://support.captureone.com/hc/en-us/articles/360002596077) · [上游源码索引](evidence/c1/upstream-references.json)

复跑在独立目录用 .NET 10 构建 Probe.csproj，指定 ProductDir 为解压后的普通发行包目录。运行 metrics.py 依次传入存放 FIXED_ROIS.json 的上一轮授权固定取样目录、烛光人像、带 ICC 的公司竖片 TIFF16、Probe.dll、同一产品目录、SDK dotnet.exe 和新输出目录。Python 需要 NumPy、Pillow、SciPy 和 tifffile。输出包含本地照片裁片，Git 只保存工具脚本和统计。[探针](evidence/c1/Probe.csproj) · [图像读回脚本](evidence/c1/metrics.py)
