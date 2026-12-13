# RC3 保持看守时正常关闭

**PASS（限定单张合成 JPEG、会话保持 Running 的正常退出）。** 当前解压 RC3 产品源码 `2f2d506b2a826087a6f5076669fa7aeb203a5108`，版本 `2.3.0+2f2d506b…`，实际 EXE SHA-256 `2d6ada0de7140bcc3d2fea79c1a3b162c44a5096154df49b22747d3a696b6335`。

2026-12-13 本轮独立场次 `watch-close-rc3-02` 新建隔离项目及 `ArchiveQA.ptlibrary`，启动普通正式 EXE。收到一张 640×480 合成 JPEG 后，**未点击停止看守**，确认 UI 仍显示“看守文件夹会话正在运行”，并独立只读查询会话为 Running、StoppedAtUtc=null，照片 Stable/Ready、素材库与交接 Ready，再通过正常“关闭窗口”按钮退出。

结果见 [watch-close-result.json](watch-close-result.json)：

- 6/6原生阶段、7/7关闭后核对通过；正常关闭耗时 **2590.20ms**，同进程退出码0，无强制终止。
- 关闭后同一会话落盘 Stopped 且有停止时间；项目、会话、联机照片、LibraryId/AssetId保持一致；库中照片1、项目链接1，交接/操作均Ready，AttemptCount=2。
- 源图、看守图、库 ContentHash 关闭前后均为 `c6e4eafeabc0993e8a7795e39213b4a6d9626bb95dfa870d17d290f376f7f713`（15952字节），未修改原始文件。
- 主库和素材库关闭前后 integrity_check 均为 `ok`，foreign_key_check 均0行。
- 2 GiB保护实际启用：Windows Job Object只为本轮产品进程设置 **2147483648字节 allocation 上限**，不启用 Kill-on-close、不调用 TerminateProcess；1900MiB预警只请求正常关闭。本轮499份采样私有内存峰 **851.32MiB**、工作集峰 **779.99MiB**、CPU时间25.47秒，未触发预警。
- 实际查看 `wc-running-before-close.png`：运行指示、就绪1/需处理0、`ARCH_0002.jpg`及渐变预览可见。原图 SHA-256为 `b60bfcb7963af516e818f317b56b3efff77d68051b80d9691343d5a97de35c62`。原截图和含路径日志仅在本机新场次保存，Git只放脱敏结果。

## 复跑

从仓库根执行，使用**新的、尚不存在**的Case路径，Product指向本轮正式解压包的 `GuangJing-x64` 目录：

```powershell
& docs/architecture/20261213/evidence/workbench/watch_close.ps1 `
  -Case '<新的隔离场次绝对路径>' `
  -Product '<RC3解压目录>/GuangJing-x64'
```

工具需要现有 .NET10 SDK及 Python3.11+，无第三方 Python包。每次另建 `Case-tools`，不覆盖旧场次；EXE摘要不符直接拒绝。`ARCH_CLOSE_WHILE_WATCHING=1` 才启用 `WatchClosePass`，默认工作台流程不变。`desktop.py` 创建非输入独立桌面并校验 `KitaoQA_` 和所有权标记；不切换用户桌面，不操作浏览器。只读观察器用于截图，不执行产品命令；所有用户操作通过原生控件。驱动等待独立 Python 读取“会话Running且图已入库”的证据后才关闭。

`watch_close.py` 使用 SQLite URI `mode=ro`，不设置 immutable、避免忽略真实WAL。仅查询隔离根的已知表，摘要及对外结果不导出用户路径。若超时，保留本轮进程与所有证据，不强杀；失败根不得复用。默认不更新 `verified.json`，也不覆盖此前 `rc3`。

首次 `watch-close-rc3-01` 仅工具编译缺少 `System.IO` 引用，未启动产品；补齐后使用全新 `-02` 场次完成上述验收。该编译记录保留，未混入产品通过数。

## 证据边界

这是“监控目录仍看守时正常关闭”，**不是** RAW native解码中途、正在复制备份、正在上传或写大图时中断的证明。关闭前特意等待照片/交接Ready，但会话仍Running；此区别记录于结果。没有启用项目复制/备份，没有真实相机、真实手机或客户页面。场次可能与其他独立QA并行，耗时和CPU不用于性能优劣比较。单次正常退出不能消除已知生命周期/全量测试失败。
