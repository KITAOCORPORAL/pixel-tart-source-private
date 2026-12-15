# Capture One 外观参考与 Sony A7 IV 验证条件

公司 Windows 的安装记录为 Capture One 16.6.1.2962，文件系统内有 SonyA7M4-ProStandard.icm、SonyA7M4-Generic.icm 和 Auto、Film Standard、Film Extra Shadow、Film High Contrast、Linear Response 五套基础曲线。开工时已有 Capture One 用户主窗口和独立运行进程，其项目、偏好、登录与许可凭据未用于实验。已将安装包附带的演示目录以及已授权 A7 IV 原片的独立副本放入公司本地研究目录。官方 Windows 多目录方法是在当前进程勾选“Open in new window”后打开其他目录；它需要操作在用的公司工作台。没有通过独立 Windows 会话获得本轮 C1 导出。也没有在既有已授权验收根找到同时具备原片 SHA、配方、输出 ICC 和有效画幅的 C1 参考 TIFF。[Windows 多窗口说明](https://support.captureone.com/hc/en-us/articles/360002649858) · [公开原片许可](../../validation/company-sony-portrait-20261210/SOURCES.json)

## 同原片实验约定与当前结果

| 记录项 | 独立 C1 参考条件 | 本轮实际光镜输入与读回 |
| --- | --- | --- |
| 原片、机身 | A7 IV / ILCE-7M4，同一 ARW 的 SHA 两侧匹配 | 公司 YCbCr 原片 6f596bb2…，及另有身份摘要的 Bayer 横竖片 |
| 相机输入配置 | 逐张记录 ProStandard 或 Generic，在同一变体上只改一项 | YCbCr 已应用相机拍摄白平衡；普通 Bayer 使用历史解码链。既有组件验证和样片信息另见 Sony 专项 |
| 基础曲线 | 第一组明确选择 Film Standard；第二组独立选择 Linear Response，记录曲线名称 | 产品自己的零调整配方。C1 的 Linear Response 依官方描述在接近最大值处仍有轻微滚降 |
| 白平衡 | Shot 和读到的实际 Kelvin / Tint，或指定可复查的灰卡点。记录取样坐标及输出 | 本专项只有经过相机解码后的 RGBA/RGB 色彩，更多传感器数据由 Sony 解码专项读回；显示域冷暖滑杆的数值不换算成 Kelvin |
| 工具与局部范围 | EV 0 及 +2 两组；高光、阴影、饱和度、锐化、降噪每组单独记值，禁用额外风格、自动修正、输出锐化，记录镜头校正 | 光镜每次只建立一项工具节点，所有数值和输入在本轮清单。实拍公司 TIFF 由此前普通 EXE 冻结，非重新拍摄 |
| 输出 | TIFF16、sRGB、原尺寸、同图裁框、物理像素方向一致；对色差计算不使用截图、浏览器卡片或有损 JPEG | 公司 TIFF16 校验 SHA 15dd1d68… / ICC SHA 2b3aa164…，物理 3080×4624、EXIF 1，取有效区的两块 320²。不同机内裁框先用四边确认共同区域 |

当前 C1 外观差、相机色卡绝对 ΔE00 都是 **未测**。缺少公司机同一 ARW 的已核对 C1 成片及对应设置，也没有在指定验收范围发现同一光源下拍摄的 A7 IV 实体色卡附实测参考数据。Capture One 已安装这个事实无法确认个人登录态或授权范围。下方实拍数字比较相同输入在光镜各工具动作前后的响应。[实测文件及程序摘要](evidence/c1/measurements.json)

## 实际覆盖的摄影样本

| 请求场景 | 可用证据 |
| --- | --- |
| 肤色、额头高光、暖光 | 已授权的肩部皮肤、肤色与头发边界局部各 384²。John Englart 烛光肖像额头 60×34，暗部 210×242；保留原取样位置。现有 ROI 的拍摄光谱、精确白点未知 |
| 暖色渐变、照明纹理 | 另有两份 384² 的暖色背景纹理和日落渐变，能比较过渡、裁切和色相，无法从像素确认现场色温 |
| 真实 Sony 特殊编码 | 公司 A7 IV 旋正全幅的上／中部各一块 320²；它们只作为已核对拍摄来源的局部，未指定为已知颜色的肤色或面料 |
| 日光与闪光同人物、混合光、白色服装、黑衣、红色面料、饱和蓝紫、深肤色阴影、高 ISO | 指定参考集中缺少可核对各自场景身份、曝光/光源条件和对照设置的配对。未用文件名或亮度阈值判断人物肤色、衣物材质或 ISO。已有建筑物饱和蓝色可用于观察，不作为标定色样 |

本机留下全尺寸原件副本、100% 裁切 PNG、浮点中间值和精确设置。独立探针对 8 个实拍局部执行 13 种处理配置，8 个零调整输出全部逐浮点相同。所有统计的中性偏色、色相、明度响应、端点数量、纹理、暗部色度和 ΔE00 均在 [测量记录](evidence/c1/measurements.json)。CIEDE2000 用发布版 Little CMS，在 D50 XYZ→Lab 的同一坐标下计算。纹理指标为 OKLab L 分量减去 σ=1.5 px 高斯后的 RMS，可包含纹理、边缘和噪声。未用它拆分光子噪声和去噪强度。8 个实拍局部全部来自已有授权摄影数据，没有夹入合成色卡。肤色三轴与基础工具的具体判断见 [肤色报告](05_SKIN_TONE.md)。

## 实际查阅的实现和许可

已逐文件获得 42 份固定源码/许可和 7 份商业官方资料，均保存长度、SHA-256、完整 URL 和相应 commit。参考软件的源码以及用户商业配置只存本地。资料日期、文件入口和许可证按条目追溯。[49 项逐文件清单](evidence/c1/upstream-references.json)

| 来源 | 具体用途和数值域 |
| --- | --- |
| Capture One / Resolve | ProStandard 关注调整后饱和色的色相过渡。Base Characteristics 的相机 ICC 和基础对比曲线分开选。Skin Tone 从照片取希望保留的色相并用 H/S/L 均匀度向目标收敛，可加局部蒙版。Resolve Color Page 的串行、并行、混合、限定器参考其公开操作。商业资料不公开私有公式 |
| darktable 4.8.1 / RawTherapee 5.11 / ART | exposure.c 的场景线性曝光；colorbalancergb.c 与 colorzones.c 分开亮度、色度与色相；RawTherapee 原始显影与曲线使用各自工作域。ART 的 ImProcFunctions::colorCorrection 针对区域蒙版和所选 YUV、HSL、Jzazbz 模式处理。GPL，限对照，不翻译为产品代码 |
| vkdt | 颜色输入模块 main-impl.glsl 的 Rec.2020 和色适应分支使用 CAT16，区别于本轮指定 Bradford；graph.c 管理图。项目分 BSD-2/GPL3，按文件核对 |
| LibRaw 0.22.2 / RawSpeed | sonycc.cpp 对 Sony YCbCr 特殊编码解包，已有相机白平衡的情况下通过后处理保护位避免重复应用。RawSpeed 的 ArwDecoder.cpp 与 RawParser.cpp 供格式识别、CFA 路径和输出范围对照。CDDL/LGPL 与 LGPL 分别核对；RawSpeed 不是该特殊 YCbCr 路径的成功对照 |
| DCamProf / ArgyllCMS | src/target.c / dcamprof.c 用目标观察值和选定光源建立相机输入配置。Argyll 的 profile/colprof.c 从测量的图卡样本插值前向设备 ICC 和反向网格，核对固定源码镜像 profile/License.txt 为 AGPLv3。没有测量文件时无法得出真实相机标定 |
| Colour / OpenColorIO / Little CMS | Colour 的 vonkries.py 和 delta_e.py 分别提供白点适应、ΔE00；OCIO MatrixOpCPU 对浮点图像执行 RGB 矩阵；Little CMS cmswtpnt.c 与 cmsxform.c 在明确 profile 和 intent 下处理白点及设备到 PCS。BSD-3-Clause / BSD-3-Clause / MIT |
| ACES / OpenDRT / AgX | ACES 1.3 的 ACESlib.Transform_Common.ctl 是明确白点与显示端转换生命周期的实现，须按 AMPAS 授权保留署名。OpenDRT 是从场景 RGB 到目标显示的 DCTL，GPLv3。AgX config.ocio 先约定 log2 曝光分配，再用 LUT 和显示设备；固定 sobotka/AgX 提交目录无顶层许可，故仅阅读；没有将这些显示变换用作相机 ICC 或移入产品 |

外观参考资料由公开端点读取，ProStandard、Base Characteristics、Skin Tone 以及 Resolve Color 页均有正文 SHA。[ProStandard](https://support.captureone.com/hc/en-us/articles/360015331377) · [基础曲线](https://support.captureone.com/hc/en-us/articles/360002424317) · [肤色](https://support.captureone.com/hc/en-us/articles/360002596077) · [Resolve Color](https://www.blackmagicdesign.com/products/davinciresolve/color)
