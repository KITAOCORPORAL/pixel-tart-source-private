# 普通 EXE 实图分割线复跑

在独立 Windows 桌面运行普通产品进程。需要 Windows x64、.NET 10 Windows Desktop SDK、Python 3.11+、Pillow、已授权的原 TIFF 和对应候选目录。`-RunRoot` 每次指定一个尚不存在的目录。

```powershell
.\run.ps1 -RunRoot 'D:\qa\split-01' -Tiff 'D:\inputs\authorized.tif' -CandidateDir 'D:\builds\ordinary-published' -Dotnet 'D:\sdk\dotnet.exe'
```

默认按普通 `a4a56567` 的 EXE、主 DLL 和 Core SHA-256 预检。复测另一个已冻结的产品构建时，可以传 `-BuildIdentity` 指定已核验的 JSON 文件，其中 `version` 为完整产品版本，`exe`、`dll`、`core` 是三个 SHA-256。脚本用独立文件副本和全新项目。`recipe.json` 保留冻结单目标工作文件的两个变体、活动配方和布局，替换实际文件路径、项目和变体身份。有原工作文件时可以用 `-SingleTargetWorkfile` 指定，预检会核对它的冻结摘要。

驱动点击照片页「适应」和「100%」，核对实际缩放、原片与调整后图层尺寸。旧冻结版还提供全尺寸 RGBA64 处理检查点。旧候选按住 B 获取原片对照，当前修复分支则按住视口的「前后对比」按钮，再松开获取调整后对照。两版均按 W 进入「左右对比」。定向按下、持按移动、松开、空移覆盖中间到左端、左端到右端和右端回中间。用程序的「关闭窗口」正常退出。50 毫秒目标间隔持续检查已创建进程的私有字节及系统工作集峰值，任一达到 2 GiB 即停止。

只读观察器按需读取 WPF 已保留绘图的分割线、裁剪区、图层次序和六个单像素 RGB 值。每个点与同一缩放、平移和坐标下的独立单图对照核对。表内像素是实际绘图层的取样值，实体鼠标与显示器输出须现场观察。观察器不保存帧；原 TIFF、包含实际路径的工作文件和完整运行目录保留在本机。

`EXE_RESULTS.json` 是原单目标工作文件复跑的脱敏回执。`verify.py <运行目录>` 可重验检查点、按阶段采样和完整退出回执。关闭阶段的私有字节峰取该阶段样本中的最大值；OS 工作集峰是该阶段观测到的操作系统进程生命周期高水位。

修复前冻结版、修复后的画笔专项普通版及默认普通版分别见 `EXE_RESULTS.json`、`FIXED_EXE_RESULTS.json`、`DEFAULT_EXE_RESULTS.json`。将后两份文件的 `application` 对象另存为 JSON，即可供 `-BuildIdentity` 复跑对应包。`SOURCE_AND_ENTRY.json` 绑定提交前构建的三项二进制身份与已提交源码 blob，并记录现场快捷方式的只读预检。

## 已提交源码的默认普通版

公司机可直接打开 [光镜实图分割线（c8e23e3 双守卫）](<E:/Kitao-IsolatedRuns/company-tiff-split-20261209/committed-c8e23e3/打开光镜实图分割线（c8e23e3 双守卫）.lnk>)。该入口准备了独立的单 TIFF 项目和运行根，使用同目录下 `ordinary-published/KitaoPhotoSelector.exe`。原 `a4a56567` 入口仍在。

`c8e23e3af20c999656406edf968e258a1dce4db8` 干净分离检出通过 .NET SDK 发布为 Windows x64 自带运行时 Release，完整产品版本含源提交号。三项专项开关、验收构建、UI 审阅和开发预览均关闭。对应 `COMMITTED_DEFAULT_EXE_RESULTS.json` 内含适应倍率的额外左右分割线及六色核对，100% 的 13 个检查点和正常退出阶段双守卫另列。另存该回执的 `application` 对象作为 `-BuildIdentity`；有原冻结工作文件时可加 `-SingleTargetWorkfile` 复现本次运行。新快捷方式只做了预检；相同普通 EXE 已在另一个独立项目和私有桌面完整启动、运行并正常关闭。