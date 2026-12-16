# 色彩管理与线性编辑

## 正式版 ICC 恢复

`2b3800e6` 修复了正式编译中 ICC 变体命令没有执行体、颜色窗口不显示对应操作及编码域混合列表不完整。没有启用整个诊断宏。照片以现有嵌入 ICC 或明确指定的输入解释，按现有 LCMS 引擎转换进编码 sRGB V1 或线性 ProPhoto D50 V2。输出目标独立记录，支持撤销。不带配置时必须确认。RAW、已有 PV8、未支持的空间操作和透明输入不会被这一入口静默转换。旧 V1 已持久化 Alpha 行为不变。颜色管理窗口以当前照片为对象，旧 WIC 打开失败时只在无活动照片的情况下允许恢复该输入。

先校验原片身份，后台按需读取 ICC、算摘要和解码，创建时同趟检查透明度。发布前复核照片、配方、代次、变体及摘要，建立带来源的独立版本。撤销、重开、输出复用既有快照和真实 ICC 内容。Overlay、SoftLight、Color 和 Luminosity 限编码域普通可编辑节点，保留线性和 GraphMix 限制。未替换已有像素公式或 LCMS 版本。

`evidence/tests/managed.py` 在独立 Windows 桌面运行正式 Release 测试程序集，参数依次是构建根、dotnet 程序及全新结果目录。限定合成 CMS 12/12、另起进程 1/1、文档及保护 11/11，共 24/24。见 [开发回归](evidence/tests/managed-dev.json)。其中三项新增测试覆盖取消无标记解释、替换原片、透明度、切图及 PV8 防暗迁。两个外部 Canon 样本用例和一项 Canon 对照未纳入此专项，不改变全仓分母。未据此推断系统 HDR、显示器校准、所有软件颜色观感或 C1 精度。

## 开发前核查

[34 个公开来源的 URL、源码版本和内容 SHA-256](evidence/research.json)。网络故障改用官方 Contents API 及 KDE GitLab，未导入第三方源文件。开源许可按所读文件及上游许可记录，未向候选包新增库、模型或配置。

- Capture One 公开文章 360002604017、360002612118、360002623357、360002588917、360002593678、360002596077，分别核对 RGB/分通道/Luma、范围、相机输入和肤色。Resolve [官方培训](https://www.blackmagicdesign.com/products/davinciresolve/training) 可读取 Colorist Guide 20 入口，结合 05 的节点操作资料。二者属于专有软件，只核对公开行为，未获取专有实现。
- darktable C/OpenCL，`rgbcurve.c` 的单调 Hermite、工作空间亮度和域外处理，以及 `highlights.c` 的重建分支。RawTherapee C++，`curves.cc` 的 65536 查表及 `iccstore.cc` 的内存 ICC。ART C++，`improccoordinator.cc` 按变化标志更新预览。三者 GPLv3 系列，仅研究。不得把 SDR 查表直接用于线性负数和高光。
- vkdt C/Vulkan 的 `graph_wait_gpu` 和逐图释放，BSD-2-Clause。RapidRAW Rust/WGSL 的 `develop.wgsl` 和 `rm_eval`/`rm_grow` 含编码转换，AGPLv3。现有后端采用 DX12，限定器保持显式域。
- OpenColorIO C++ BSD-3-Clause 的 LUT1D CPU 半浮点索引，OpenImageIO C++ Apache-2.0 的 `color_ocio.cpp` 处理器构建和预乘边界。LCMS C MIT 的 `cmsxform.c`、`cmsgamma.c` 核对变换和曲线边界。产品仍用固定 LCMS 2.12。LibRaw C++ 双许可 LGPL-2.1 / CDDL，`dcraw_process.cpp` 将黑位、增益、重建与后期分开。显影后亮度调整无法找回已裁切传感器数据。
- digiKam 新 KDE 主线 `9bd8cd42645ade3c6d359a56d6fff24f2d4dade4`，Qt C++ GPL-2.0-or-later，AlbumManager 扫描与位置状态分离。Eagle 公开条目与缩略图接口只作为读取参考。项目仍按光镜已有身份、版本和缓存管理。
