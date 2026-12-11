# Sony A7 IV 竖拍曝光滑杆

普通光镜从授权 A7 IV 两张同名 Bayer ARW 的副本新建独立项目。B 是 EXIF 方向 8 的全画幅竖拍；源 SHA-256 为 `142d6b48607724aea500ac64929e9df1ac7de0178065f0e09d6030155ff60eb8`。正式构图样片和原始会话均保留。 [来源与授权](../../company-sony-portrait-20261210/SOURCES.json)

用已创建的私有 Windows 桌面重开普通自带运行时 x64 Release。脚本根据实际 `Thumb` 坐标发送 `WM_MOUSEMOVE`、`WM_LBUTTONDOWN`、`WM_LBUTTONUP`，记录 WPF 接收的按下、拖动、放开与真实 `ValueChanged`，以同进程 QPC 时钟观察 WPF 保留绘图的换帧与 5 点 RGB。首帧耗时从第一个有效输入引发的 `ValueChanged` 算起。释放耗时从窗口收到鼠标松手算到下一张稳定精细画出。画框、位图尺寸、文件身份和显示样点随帧记录。普通保存入口落盘后从会话文件核对曝光值。该回放记录定向输入与 WPF 保留绘图，实体鼠标手感和面板扫描出光时间待验。

| 普通程序 | 有效笔数 | 首次改变至画出中位数（范围） | 松手至精细画出中位数（范围） | 松手前画出次数 |
| --- | ---: | --- | --- | --- |
| `934d0205` 基线 | 4 | 760 ms（667–792） | 850 ms（815–934） | 每笔 0 |
| `ac9c1d58` 曝光调度修订 | 4 | 138 ms（120–194） | 411 ms（395–450） | 每笔 4–5 |
| 加入相框可见性修订的隔离诊断包 | 6 | 246 ms（118–446） | 505 ms（401–901） | 每笔 1–5 |

Windows 消息回放可能合并移动，14 个同坐标序列在个别运行落到不同 EV。按每笔实际最终 EV 核对区分帧变化和配方差异。相同 `+2.649271844660349 EV` 的前后程序，1600 长边预览的五点 RGB 逐项一致，画面矩形一致。专门的 WPF 回归还逐像素比较精细渲染，验证旧渲染无法在新输入后发布，并确认一笔一次撤销。 [逐笔、配方、守卫和退出回执](RESULTS.json)

基线在持续拖动时每次更新都会取消在跑的代理绘制，松手后再经过精细预览等待。`ac9c1d58` 接通曝光滑杆的拖动做成一次编辑，拖动中串行消费最新配方，松手就启动当前配方的精细帧。基线四次均被 2 GiB 私有内存守卫停止。曝光修订后，普通程序仍在两次回放中触发私有守卫，另外两次经过保存正常退出。此时观察到隐藏的光片页随当前调整帧启用 9 次相框缩略任务，旧启动和初始曝光各完成一批 18 张相框卡，同时下一笔中启动的新任务会替换较早的任务。

`505d1ae0` 按光片页现有的可见状态触发相框缩略任务，隐藏时停止。只改这两个源码文件的普通诊断包两次均完成 3 笔、保存并正常退出，观察到 0 个隐藏相框任务。私有峰值为 1661.0 / 1774.9 MiB，Windows 记录的峰值工作集为 1646.6 / 1755.6 MiB。对照的未修订运行在第 2 笔私有峰值 2052.7 MiB 时被原守卫停止，峰值工作集为 1872.3 MiB。所有运行沿用私有字节和系统峰值工作集两项 2 GiB 守卫。新 WPF 测试确认打开光片页从当前配方生成相框卡，离开后当前任务无法发布。`R54ClosureUiTests` 在基线及相框可见性修订包均停在原有的节点工具查找（第 24 行），两项独立专项回归通过。 [原始运行目录](<E:/Kitao-IsolatedRuns/company-raw-darkroom-20261211/exposure>)

```powershell
& ./run.ps1 -Case $newIsolatedRun -Product $publishedPackage -Fixture $verifiedA7M4Case -Sdk $dotnet10 -Gestures 3
python -B ./summarize.py $runs --group baseline baseline-07 baseline-08 baseline-09 baseline-03 --group exposureOnly fixed-01 fixed-02 fixed-03 frame-ungated --group hiddenCardsGated frame-gated-01 frame-gated-02
```
