# 图像行处理独立基准

本轮实际 HEAD `53bdddd1f531220d3b9b6f882f3393492fb2c7a4`；产品调度源码提交 `8b11c26f1c0bae29ecd91e27576366e4bf979d75`。该目录只含方法与不可逆摘要，不含 RAW/照片/成片或可执行文件。

`Program.cs` 的 current 通过反射一次创建委托，直接调用已验普通 Release 的 **原始** `RAWSelectionAssistant.Core.dll` 内部 `HighPrecisionExportRows.TryCreate/FillRow`；不是改写当前实现。旧对照来自 `8b11c26f^` 的同一文件，仅将类型名改为 `RowsBefore` 编入独立宿主。两者使用相同正式 Core 的调色、量化、内存池；差别限制在提交的行调度。发布 Core SHA-256 为 `e8e4a7317c9da4140e0005d3f5cd8518296c2f95e6186e964b8347528fc54ec7`，版本 `2.3.0+8b11c26f1c0bae29ecd91e27576366e4bf979d75`。

## 实际运行

- Windows 10.0.26300，i7-14700KF（20核/28逻辑处理器），SDK 10.0.401，运行时10.0.12。GPU 只做只读 inventory：5060 Ti，16311 MiB，610.88；基准没有 GPU 工作。
- 计时期间**全仓测试仍并发运行**，不是独占机器，不是普通窗口响应测试。
- 9个尺寸/堆栈条件 × `DOTNET_PROCESSOR_COUNT=1/2/4/28`，每格新进程，各路径小图预热后旧、新、新、旧、旧、新，各3次。此变量改变 .NET 所见处理器数和调度启发，不绑定CPU核心，不等同四台物理机器，尤其不能把“2”称为固定双核跑分。
- 最大源6000×4000，float RGB单帧288,000,000字节，逐行量化并流式SHA-256，不保留全图输出。两版共享同一不可变源和同一冻结参数；输出相等断言逐轮执行，跨处理器摘要另核对。
- `results/` 默认分层JIT首轮保留。首轮小尺寸单逻辑组出现约950ms→515ms的晋升漂移，不能拿混合中位数宣称串行退化。
- `results-stable/` 复跑使用 `DOTNET_TieredCompilation=0`，其他矩阵及交替顺序相同。它是明确设置的受控比较，不能替代普通产品默认JIT耗时。主报告采用此轮，首轮不删。
- 行耗时包含算子、分块、量化、每行预算采样与SHA256，不含磁盘、TIFF容器、源SHA、RAW解码、WIC、ICC、UI/网络。`peakScratchAccountedBytes` 在每行填充后采样，会包括池内空闲槽，但不计未登记原生/WIC；不是精确RSS。
- 10ms采样私有字节/工作集，另存OS峰值工作集。仅针对本宿主的1.7GiB守卫；未触发。每次导出后断言 `AccountedBytes` 回到原值，无强制GC。

## 复跑

`build.ps1` 只编译，不自动运行。选尚不存在的本机输出目录，例如 `recheck01`，传仓库和上列已验发布包路径。此脚本在指定新目录生成旧对照源码并编译，正式代码不修改。

```powershell
& ./build.ps1 -Repo '<仓库>' -ProductDir '<已验release-8b11c26f>' -RunRoot (Join-Path $env:TEMP 'GuangJing-Rows-recheck01')
# 与其他计时任务错峰后，按 build 输出运行 run_stable.py；run.py 是默认JIT对照。
```

每个结果文件含6次原值、完整输出像素SHA、实际worker数、资源归零与内存。SUMMARY(-stable).json 汇总中位数及原结果文件SHA。`ENVIRONMENT.json` 留下开始时并发进程与只读硬件清单，未收录本机账户路径或凭据。该微基准没有重新执行普通EXE、真实RAW、解码器失败注入、GPU设备丢失、手机或客户绘制，不扩张为这些验证。
