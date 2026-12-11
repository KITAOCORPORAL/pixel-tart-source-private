# 暗室曝光滑杆的临时 sRGB 裁切检查

读值来自当前曝光配方生成的显示参考 sRGB、D65、非线性 RGB float32。产品的相机白平衡、曝光肩部、色域映射和图层合成已经完成。宽域文档经原有向 sRGB 的变换后进入此检查。对三个最终通道分别比较 `>=1` 与 `<=0`，位置在显示适配器的硬裁切、8 位舍入和监视器 ICC 之前。已经在早期节点恢复或压缩回可表示范围的高光按其最终值处理。可读的是 sRGB 输出端点，传感器饱和和实际显示器亮度各有不同的观测域。

基础影调路径本身在 `ColorStudioToolProcessor.EncodeGamut` 作最大通道归一化，因此恰等于 1 的端点也标记。量尺在 `.9999`、`.001` 不报警，即便这两者显示为 255、0。彩色实块代表上端，条纹代表下端，同一像素两端同时触及时交错显示。未命中像素以暗灰呈现，透明度沿用原图。取样分辨率来自编辑预览；普通 RAW 使用现有最长边 1600 的浮点代理，大栅格使用已有交互代理，图层与产品相同。下采样不能证明全幅每个单像素是否触边。

| 固定上游 | 查阅内容和使用边界 |
| --- | --- |
| darktable 4.8.1 · `fb0eb997e62c6dd52966cd35911c74afa150e209`，`src/iop/overexposed.c::process` | `DT_CLIPPING_PREVIEW_ANYRGB` 将像素换到所选直方图空间再比较浮点上端。阈值为 `upper/100`，下端为可配置 EV。`commit_params` 将警告限于交互视图。源码文件 SHA-256 `46ee70a0a9c6041680566049294968da79b4c4ff6551c4bb83b49e57c6acd40a`，GPL-3.0-or-later。[源码](https://github.com/darktable-org/darktable/blob/fb0eb997e62c6dd52966cd35911c74afa150e209/src/iop/overexposed.c) · [许可](https://github.com/darktable-org/darktable/blob/fb0eb997e62c6dd52966cd35911c74afa150e209/LICENSE) |
| RawTherapee 5.11 · `db575c6690d30ce6428c0e1383bec8b8f1fb8d21`，`rtgui/cropwindow.cc::CropWindow::expose` | `showClippedHighlights` 与逐通道选择检查 `currWS`，阈值来自 `options.highlightThreshold`。UI 工作像素和显示器预览分开。文件 SHA-256 `de0a21666b9fe089d1abd0dab83e93b0db6676fe5c39ae95d7da86ed0842ce9d`。GPL-3.0-or-later。[源码](https://github.com/RawTherapee/RawTherapee/blob/db575c6690d30ce6428c0e1383bec8b8f1fb8d21/rtgui/cropwindow.cc) · [许可](https://github.com/RawTherapee/RawTherapee/blob/db575c6690d30ce6428c0e1383bec8b8f1fb8d21/LICENSE) |

以上两份实现只用于核对处理位置、通道选择与显示生命周期。版本化的产品渲染、PV4/PV5/PV6、导出编码以及配方模型不随此查看状态修改。没有引入上游代码或组件。两项 `SrgbOutputClippingTests` 检查七种通道组合、混合亮暗端、最终量化与错误空间，数值比较逐字节执行。

人像为 John Englart 的 *Earthhour 2015 candlelight self-portrait*，作者在 2015 年地球一小时用手机在烛光下自拍。本轮使用的 Commons 960×720 JPEG SHA-256 为 `83cc16fe93b62460bbe5850be4872af7c4edc2f91c7dcd9e3f4d4a9eb4346769`。本目录中的人像衍生截图沿用 CC BY-SA 2.0，改动为在光镜调曝光、输出告警和取景缩放。该照片没有相机或皮肤颜色标定用途。[原图与许可说明](https://commons.wikimedia.org/wiki/File:Earthhour_2015_candlelight_self-portrait_(16979770399).jpg) · [CC BY-SA 2.0](https://creativecommons.org/licenses/by-sa/2.0/) · [验收使用的分辨率](https://upload.wikimedia.org/wikipedia/commons/thumb/0/0a/Earthhour_2015_candlelight_self-portrait_%2816979770399%29.jpg/960px-Earthhour_2015_candlelight_self-portrait_%2816979770399%29.jpg)
