# 普通 EXE 衣领转折复跑

在 Windows 上使用已验证的 `5b0966b2` x64 普通候选和 .NET 10 Windows Desktop SDK。Python 需安装 Pillow 和 NumPy。此目录包含原生窗口驱动和隔离桌面启动器；固定输入在相邻 `replay` 目录。

在本目录运行，`-CandidateDir` 指定包含 `KitaoPhotoSelector.exe` 的已发布目录，`-RunRoot` 每次选一个尚不存在的目录。启动前会核对 EXE、主 DLL、Core DLL 和原图的 SHA-256。若 .NET 10 SDK 已在 PATH 中，可以省略 `-Dotnet`。

```powershell
.\run.ps1 -CandidateDir 'D:\builds\published-5b0966b2' -RunRoot 'D:\qa\new-collar' -Dotnet 'D:\sdk\dotnet.exe'
```
脚本在独立 Windows 桌面打开普通候选的「照片调色」页。第一个进程从同一变体导出零曝光和 +1.4 EV 全图曝光。第二个进程在适应视图按 B，向本进程窗口按下、移动并松开，保存后执行撤销、重做和「导出 → 快速导出所选」。第三个进程重开同一项目、保存后再从相同菜单导出。每次启动都监控私有字节和系统工作集峰值，任一达到 2 GiB 即停止该次进程。

可在运行目录中打开 `control-painted` 和 `control-reopen` 的 JPEG。`verify.py` 会校验四份侧车和实际文件、三个普通进程的退出记录，以及五点笔迹和配方的保存结果，再用 Pillow 解码全部 960 × 640 RGB 像素。在这张灰阶夹具上，按实际保存折线将两个对照成片混合，用于检查最终成片的局部曝光位置及强弱。允许 2 个 RGB8 级的误差以覆盖舍入和 JPEG 量化。精确羽化数值另见同级 `replay` 的蒙版验证。仅重验已有导出可执行 `python -B verify.py <运行目录>`。

本页回执对应 `E:\Kitao-IsolatedRuns\company-brush-shapes-20261208\portable-run-01`。驱动和夹具随仓库复制到全新目录后，在另一空目录从头执行，三个普通进程退出码均为 0。该轮 JPEG 与此前 `collar-04` 的首次归档逐字节相同。实体鼠标手感待现场操作。
