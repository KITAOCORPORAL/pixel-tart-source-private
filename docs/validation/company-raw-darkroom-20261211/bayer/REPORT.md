# A7M4 Bayer 横片与竖片的普通交付回归

正式自包含 Windows x64 Release 的产品源码为 `d28795e43b5620f98b95d77b57d23663c23defb9`。公司机在独立项目 `E:\Kitao-IsolatedRuns\company-raw-darkroom-20261211\bayer-confirmed-full01` 从普通归片页重新扫描两份同名的原始 ARW。Bayer 横片 A 为方向 1、14 位，竖片 B 为方向 8、12 位，两张均为 Sony ILCE-7M4、APS-C Off。A 的来源为 raw.pixls.us 的 CC0 图库，B 由 Ryan Breitkreutz 拍摄，经 Signature Edits 授权。[原片及许可](../../company-sony-portrait-20261210/SOURCES.json)

首次扫描到首帧 **19.552 秒**，其中点“编辑已索引照片”到显示首帧为 **12.653 秒**。两张原片分别评为四星、五星。桌面 Chrome 先看到两张，锁定 r5 时只选择 B 的 +1.25 EV 亮版。摄影师随后将 B 的 −1.50 EV 暗版设为主变体。整个程序关闭重开后，两类导出各自仍使用对应的版本。摄影师最后手工只勾 A，客户交付依然只导出 B；胶片条徽标与照片信息均指向 B 的已确认亮版。[照片、确认结果和每次导出的实际版本](DELIVERY.json)

新旧两套普通程序 `d28795e4` 和 `934d0205` 各自生成的七份 TIFF16、两份 JPEG8 逐项核对。九对完整文件均逐字节相同，独立解码所得的全幅 RGB、ICC、方向、尺寸和位深相同。亮版 B 的 RGB16 摘要始于 `f32030664519885e`，暗版 B 始于 `410759cf62a5ee50`。两幅 B 均为 **4688×7028**，A 为 **7028×4688**。两版 B 的标准化预览 RGB8 平均相差 62.98 级。新建项目使用自己的目标、变体及相册 ID，回执分别追溯到同一份原件和各自的冻结版本。[九份输出与旧版的实测对照](RESULTS.json) · [本次客户亮版 B](<E:/Kitao-IsolatedRuns/company-raw-darkroom-20261211/bayer-confirmed-full01/second/FRAME_仿色.tif>) · [本次暗主 B](<E:/Kitao-IsolatedRuns/company-raw-darkroom-20261211/bayer-confirmed-full01/reopen-main/FRAME_仿色.tif>)

实际胶片条、暗室、客户页 Chrome 卡片及全幅成片均保留 B 的塔尖、屋檐、右侧树与装饰、底部台阶。亮版客户卡片在 147×220 显示像素内左边缘的最佳匹配相差 1 个显示像素，其余三边为 0。横片 A 的四边均为 0。最终 JPEG/TIFF 均为方向 1、嵌入相同 sRGB ICC。[本次暗室／客户页／成片图版](COMPOSITION.png)

## 耗时和内存

两个守卫独立检查普通产品进程的私有字节和 Windows 历史最高工作集，上限各为 2 GiB。六个普通进程均正常退出 0。最高点属于 PID 49352 的第一次客户 TIFF 导出，采到私有峰值 **1,505,792,000 B**，操作系统记录工作集高水位 **1,536,540,672 B**，分别距守卫 **611.96 MiB、582.64 MiB**。峰值时有两张全幅 RGB float32 主图，各 395,367,168 B，B 的编辑器与目标引用同一缓冲区。最近一次图像对象状态变更早于该峰值 28.796 秒，最近进程采样早 4.074 毫秒且私有字节相同。原生暂存及等待 GC 的对象未逐一计量。[六个进程、逐阶段原始计量及帧持有快照](STAGES.json)

| 操作 | 耗时（秒） | 操作中私有峰值（MiB） | 操作中采样工作集峰值（MiB） |
| --- | ---: | ---: | ---: |
| 冷启动后扫描 | 4.699 | 330.88 | 347.57 |
| 从编辑入口到暗室首帧 | 12.653 | 1349.83 | 1249.11 |
| 切到横片 A | 2.169 | 1228.09 | 1241.38 |
| 切到竖片 B | 2.409 | 1311.40 | 1314.66 |
| 两张照片准备送选 | 25.948 | 1345.05 | 1367.89 |
| 主变体 TIFF 首次写出 | 8.469 | 1429.36 | 1455.22 |
| 客户 TIFF 首次写出 | 8.503 | 1434.97 | 1465.36 |
| 重开后主变体 TIFF 写出 | 8.601 | 1382.13 | 1360.59 |
| 重开后客户 TIFF 写出 | 8.730 | 1374.91 | 1367.61 |
| 客户亮版 B 写出 JPEG | 11.482 | 1346.91 | 1351.75 |
| 横片 A 写出 JPEG | 3.210 | 1367.10 | 1353.04 |

扫描和切片耗时取动作标记的守卫采样起止时间。导出耗时从输出目录被普通对话框接受到导出回执写入。工作集峰值列只纳入该操作时间窗口的实际采样。表上方的两个进程高水位覆盖整次操作，包括文件夹对话框。

## 冻结包及解码器核对

在正在读片的普通进程中核对实际 EXE、主 DLL、Core 及 `raw_r.dll` 映射路径、SHA-256、工作项目参数，与发布目录逐项相符。该 Bayer 进程的模块记录只读到原有 LibRaw。独立探针对公司 Sony YCbCr 原片和两份 Bayer 进行实际 open/develop，旧库对两个 Bayer 的 open、unpack、dcraw_process 均为 0，专用侧车对它们的 open 均为 −2。公司 YCbCr 原片的两路值则是 −2、0，正式侧车实读 RGB48 85,451,520 字节并验证完整摘要与释放流程。公司原片和它的派生画面均保存在公司机；本目录图版只使用两份已有许可的 Bayer 照片。[映像与三份输入的准入记录](RESULTS.json) · [准入复跑程序](../decoder/check_admission.py)

使用已有普通桌面及专属服务回放，选 `-Phase full`，再依次执行 `manual-tail`、`customer-jpeg`、`control-jpeg`。设置 `SONY_COMPOSITION=1`、`SONY_MEMORY_PROFILE=1`，使用尚不存在的隔离目录、对应冻结产品包和两份独立 RAW。随后运行 `verify_upper.py`、`delivery/verify.py`、`composition.py` 及 `memory.py --case a7m4-final <case> --compact`；旧候选保留了同一组原片的参照成片。[原桌面回放说明](../../company-sony-raw-delivery-20261209/desktop/README.md) · [同原片参照与复跑命令](../../company-sony-portrait-20261210/REPORT.md)
