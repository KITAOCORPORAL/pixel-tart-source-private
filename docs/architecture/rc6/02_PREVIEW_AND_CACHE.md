# RC6 预览与缓存

## 第七包交付结果

**PASS，限定原 32 键场景**。从 RC5 的 16 次画面变化提升到第七包 `6d133e28` 的 32/32 次正确绘图。输入间隔中位 125.76 ms，输入至 WPF 绘图 P50 为 58.12 ms，P95 为 72.40 ms，首键 81.21 ms 也是最慢的一次。逐键核对未看到错图或旧图回写。只在两张已解码实拍 ARW 的往返中成立，终点包含观察器调度，未直接测量显示器。详见[逐键阶段](STAGES.md)、[独占回执](evidence/interaction/release07/arrows-final01.json)及[调色与资源](03_DARKROOM_PERFORMANCE.md)。

这一轮代理和位图合并构造仅首键记录到一次。当前做法让同一资源的请求共用生成任务，切图时只取消旧等待，提交到画面前再次核对当前照片。预取只沿最近方向选一张会话内已有母片，未实现按速度扩大范围，不会为预取额外解码 RAW。没有用相机内嵌 JPEG 替代编辑结果。当前不能据此推断在 32 张从未打开过的 RAW 上也能达到同样速度。

## 实际改动

正式产品继续使用 WPF 和现有高精度 RAW 母片。预览没有改处理版本、采样公式、ICC、方向、位深或导出。

- 方向键以“最新请求照片”推进，而不是等待上一次照片载入后才移动游标。反向浏览从最新请求位置开始。
- 激活代次与取消提前到进入方法时，关闭比较及胶片任务之后再次检查代次，防止异步等待后旧请求重新取得控制权。
- 已解码 legacy RAW 的 1600px float 代理及冻结 RGB24 位图按 decode generation 缓存，最多 3 项、64 MiB；GC 报告内存压力时压到 24 MiB。按 float RGB 的 12 bytes/pixel 和实际 WPF 像素格式计费。它不额外持有完整 RAW 母片。
- 同一 generation 的代理构造合并为一个任务。选片取消仅取消等待者；会话关闭取消共享构造，最多同时 2 个生成任务，旧结果仍须通过激活代次才能显示。避免 125ms 切片把即将完成的代理丢弃、下一次又重建。
- 相邻预测仅针对已经由当前会话解码的母片，按最近方向选择一张；不读取新原片、不新增 RAW 解码、不预设大图库都能命中。反向输入即时修改预测方向。
- 800px 交互 float/显示代理保留同样的 3 项、24 MiB LRU；普通源缓存命中会移动到队首，按真实位图格式计算成本。
- 代理生成移出 UI 线程；源身份每次仍完整 SHA256，1 MiB、异步顺序读取。导出及送选的内容身份核验没有放松。
- 切片期间分析安静期由 120ms 改为 300ms，保持停止后直方图及色云更新。开发时曾对旧暗室 `EditorOnPropertyChanged` 整段加可见性早退，但会跳过工具复位、采样、节点选择和布局同步，引起5项已通过WPF回退；第三包已经撤回整段早退及伪造 `SourceImage` 的恢复事件。保留原 `RequestImageDetail` 对可见、已加载和有效视口尺寸的检查，只阻止隐藏视口请求昂贵高清图片。
- V4 CPU/GPU 返回的已拥有 float 结果在冻结显示位图生成后释放，缩略图同样处理。

## 根因与开发期实机结果

RC5 原标准是 32 次方向键、约 125ms 间隔，以 WPF 保留绘图而非显示器扫描为终点。RC5 只有 16 帧，FAIL。

开发初版把代理移到后台但继续让每次切片取消它，反而只有 2 帧。新增阶段 trace 证明 A 代理约 65–130ms，源哈希约 20–80ms，旧请求在代理完成后、UI continuation 前取消，构造结果未缓存；A 每次重建，B 回退至当前代理。不能将这个失败省略。共享任务修正后，四次完整实机均为 28 帧，后段画面正确交替；原 32/32 门槛仍 FAIL。

| 开发组 | 画面 | 观察到画面的延迟 P50/P95 | 私有峰 MiB | 判定 |
|---|---:|---:|---:|---|
| 初版05/06/07 | 2/32 | 约209–214 / 214–218ms | 1280级 | FAIL；05另缺资源采样 |
| 共享代理08 | 28/32 | 85.13 / 100.53ms | 939.95 | FAIL |
| 后台分析09 | 28/32 | 84.17 / 106.61ms | 899.07 | FAIL |
| 顺序哈希10 | 28/32 | 68.07 / 88.55ms | 939.02 | FAIL |
| 相邻预热11 | 28/32 | 69.26 / 91.85ms | 930.95 | FAIL |

**上述延迟仅包括已经观察到的画面，缺失输入未计入，不能宣称所有照片100ms内变化。** 11组前段冷切片缺4次，末28帧顺序为AB重复14次、无旧帧晚回写，原尺寸1600代理及原片SHA核对沿用。整组CPU累计35.83秒，包含启动、菜单、筛选、保存和空闲，不是仅切片CPU成本；整卡峰11%、显存4399MiB不能归给本进程。GPU并未因这项缓存改为处理引擎。

这些为 `RC6Preview` 开发配置、产品版本 `2.3.0` 的独立解压目录结果，不是最终 Release 的源码绑定验收。真实窗口在独立非输入桌面运行，没有使用 Browser、WebView、CDP，没有干扰用户桌面。原始日志、TRX、图像及含机器路径trace只保留本机 `artifacts/gj-rc6/preview`；脱敏数字及draw摘要见 [development-results.json](evidence/preview/development-results.json)。最终包的独立结果见下文和[逐键计时](STAGES.md)。

## 复测

[run.ps1](evidence/preview/run.ps1) 沿用原驱动、原观察器、原2GiB停止器、32次输入和相同样片，增加正式包 manifest 的 sourceCommit/二进制摘要检查。示例：

```powershell
& docs/architecture/rc6/evidence/preview/run.ps1 -Case <新隔离目录> -Product <解压后的GuangJing-x64> -Manifest <正式package.json> -PhotoA <授权A> -PhotoB <授权B> -Arrows
python -B docs/architecture/rc6/evidence/preview/verify.py <隔离目录> <正式package.json> <新报告.json> --arrows
```

Python 需要 psutil；可在独立目录安装后以 PYTHONPATH 指向它。runner固定取 `@(Get-Command python.exe -CommandType Application)[0].Source`，避免多个命中路径被拼成无效文件名。资源采样用隐藏 ProcessStartInfo，未自动打开浏览器。

不传 `-Arrows` 沿用切片、曝光拖动、保存、两次重开完整测试。判断器保留原始失败断言，逐键不足即非零退出。`GUANGJING_PREVIEW_TRACE` 仅在明确隔离运行时生效，退出时保存最多20000条不含路径和像素的阶段记录，正常产品默认无日志线程及逐像素开销。阶段包含 SourceIdentityAndHash、RawNavigationCache、RawProxyAndBitmap、InteractiveSourceCache、RestoreEditor、CommitSource、SourceReady；输入和真实绘图由外部QPC观察器对齐。

## 回归与边界

预览/调度/虚拟化选定34项：33 PASS、1未运行（已有需要显式DPI证据配置用例），0失败。主缓存新增测试验证未完成导航游标推进、取消等待后复用同一代理、逐float像素与原方法一致、decode代次改变拒绝同对象复用。最后预测改动后3项窄回归PASS，V4补释放后4项PASS。完整计数和原TRX摘要在 [tests.json](evidence/preview/tests.json)。最终全仓以 RC6 总报告为准。

未完成：磁盘代理缓存统一、全部RAW相邻自动解码、跨照片专业RAW母片预测、统一所有原生/GPU资源会计、所有源请求单队列优先级、全过程每阶段P50/P95。当前代理上限是增量改进，不等于全部产品缓存均纳入资源预算；逐类计费、软压力目标、租约与未统一模块见 [资源现状](RESOURCES.md)。GTX1650和5000份不同真实RAW未测。关闭后异步在途任务退栈仍受token和disposed门禁，不主动GC。

## 参考实现与许可证

本轮实际读取官方GitHub固定源码，摘要在 [source-research.json](evidence/preview/source-research.json)。仅借鉴缓存身份、上限和任务生命周期原则，独立实现；没有复制GPL/AGPL代码，没有引入新运行依赖。

| 参考 | 固定提交 | 具体入口/方法 | 许可证与局限 |
|---|---|---|---|
| darktable C/GTK | 2799e97753b9f45ecd5904da9639b62fb203fabd | src/common/mipmap_cache.c，mipmap获取/释放；src/control/jobs/image_jobs.c | GPL-3.0；mipmap并非光镜配方/身份协议，代码不能直接移入 |
| RawTherapee C++/GTK | ed85e6628fdc7a7ef305cb8c32c7075f70111abf | rtgui/previewloader.cc PreviewLoader::Impl；rtgui/cachemanager.cc CacheManager | GPL-3.0；源预览与精细显影不同，不能把快速预览当最终色彩 |
| digiKam C++/Qt（历史镜像） | 33d0457e20adda97c003f3dee652a1749406ff9f | core/libs/threadimageio/preview/previewloadthread.cpp，createLoadingDescription含profile | KDE/digikam GitHub镜像该头停2019年，仅历史对照，不称最新上游；该旧记录不替代下行官方核查 |
| digiKam KDE Invent官方主仓 | fa92155e0f66faf6ca1b0566eb2a48050e882cf2 | preview/previewloadthread.cpp 的 loadFast/loadFastButLarge/loadHighQuality；fileio/loadingcache.cpp；engine/managedloadsavethread.cpp | 核查文件SPDX GPL-2.0-or-later；固定源码CMake版本9.3.0，未据此宣称最新已发布包；仅研究，不复制GPL实现 |
| RapidRAW Rust/Tauri/React | 27cb481eb5fdc8e99f86c9143acffb6ed5a00182 | src-tauri/src/render/preview_worker.rs；src/utils/ImageLRUCache.ts | AGPL-3.0；任务及前端缓存不能证明光镜高精度像素一致 |
| libvips C | a006f6a107bffb6ed36ae187ebc57b16c0b55094 | libvips/iofuncs/cache.c；libvips/conversion/tilecache.c | LGPL-2.1；operation/tile cache不同于全图摄影配方缓存，codec scratch非硬上限 |
| Microsoft WPF C# | 1300aebcf85c0f34399fab6e69a3483cddd00643 | BitmapImage.cs，DecodePixelWidth/Height、OnLoad缓存及decoder生命周期 | MIT；Freeze仅线程可共享，不证明完全脱离decoder或原生资源费用 |

对预测采取保守选择：仅复用已有母片，保留RAW新增解码0及旧色彩处理结果；没有启用相机内嵌JPEG，因为相机风格与编辑结果色彩差异未做可复现校验。

## 第三包独占复测（历史）

全仓及其它自有UI/GPU测试结束后，同一 `d682de87` 正式包串行复测原32键和曝光完整链。32/32逐键严格PASS，实际输入中位125.816ms，输入至绘图P50/P95 58.316/70.735ms、最大96.745ms；末帧及原片正确。原曝光完整链也严格PASS。此前第三包另两轮32/32和30/32、第二包1/32两轮及全部开发失败仍保留，不能据一次独占通过宣称各种系统负载下都稳定。详见 [03 第三包记录](03_DARKROOM_PERFORMANCE.md)及 [独占32原回执](evidence/interaction/release03-exclusive/arrows.json)。色温连续drag已明显改善，高光/阴影仍较慢，未修改像素算法、位深或资源停止器。


### digiKam 官方主仓补核

以命令行HTTP GET直接读取 [KDE Invent graphics/digikam](https://invent.kde.org/graphics/digikam)，提交API返回固定头 `fa92155e0f66faf6ca1b0566eb2a48050e882cf2`。随后按该完整commit重新GET源码、CMake和许可证，HTTP均200、保存每份响应长度/摘要和有限具体源码摘录，见 [官方研究记录](evidence/preview/digikam-official-research.json)。CMake声明9.3.0，这是本次可访问源码的版本，不是独立核实的“最新正式发布包”。最初猜测的 `cache/loadingcache.cpp` 返回404，官方tree核实实际为 `fileio/loadingcache.cpp`，失败也保留。

具体行为：`PreviewLoadThread`分Fast/FastButLarge/HighQuality请求，`createLoadingDescription`在启用受管预览时把显示ICC或sRGB写入post-processing描述；不是简单按文件路径合并不同色彩预览。`LoadingCache`使用独立`QCache<QString,DImg/QImage/QPixmap>`，图像缓存按物理内存6%并限制100–1024MiB初始化，图像成本检查使用`DImg.memorySize()/1024`，缩略图另按数量配置；同时按cache key登记/取得在途`LoadingProcess`。`ManagedLoadSaveThread`提供移除旧请求、前插/后插和预载策略，前台任务可停止并推迟预载任务；不能把只改队列顺序等同GPU提速。

这些入口支持本轮“多级缓存、区分完整请求身份、共享在途工作、前景优先/后台预取”架构研究，但未运行digiKam本身或做同RAW数值/性能比较，也没有移植其GPL代码。所读预览、cache、调度源码均标明 `GPL-2.0-or-later`；根COPYING指向 `LICENSES/GPL-2.0-or-later.txt`，许可证文本实际读取并留摘要。光镜现有处理版本和像素算法仍不因此变化；前面旧GitHub镜像的陈旧性限制继续保留。

## 第四包独占复验（117c79ce，另列新成绩）

第四包 `117c79ce34c0bf00c3658062fb7b71abf80da38b` 在同源DPI全量结束且其它自有UI/testhost/GPU专项停止后，串行复验原32键和曝光完整链及3工具。原32 **32/32严格PASS**，输入间隔中位125.407ms，输入至保留绘图P50/P95 **64.447/80.509ms**、最大94.966ms；原件、末帧及逐键归属正确。原曝光完整链PASS，首变97.927/246.879ms、松手265.747/624.784ms，保存和两次重开一致。三工具各3drag最终帧、保存重开正确，全部保留2GiB守卫。

第四包资料见 [03第四包附录](03_DARKROOM_PERFORMANCE.md)和 [第四包原32回执](evidence/interaction/release04/arrows-final01.json)。前三包历史（含第三包独占58.316/70.735ms）与全部失败不改，不能将其标为第四包。高光去重探针每次仅变化一次，阴影也有等待，不据32键PASS宣称所有调色工具流畅。

## 第五包弱身份键专项

源码修复 `038a194e549c0b6865d1ac377aa98efd49c4f9f1` 已进入第五候选源 `ab0c8983d8c87851010f5ab9c61cf5d01846a5da`。交互源24MiB/最多3项LRU的完整位图和RAW身份键改为弱引用；缩小后的WPF位图按既有变换结果逐像素脱离 `TransformedBitmap.Source`，避免由代理反向保留完整源图。小图本身就是输出时以弱alias保存，同时仍保守计费；退役项清理、锁内复查和clear epoch防止并发重复条目与已清缓存回插。此项不改采样、格式、alpha、DPI、RAW float、处理版本或色彩算法。

[弱身份键专项回执](evidence/interaction/release05/weak-input-targeted.json)：选定WPF测试 **11/11 PASS、0失败、0跳过**。包括精确像素/float一致性、弱身份退役与小图alias、8个并发请求共用最终条目、24MiB预算和原交互调度回归。测试用 `WeakReference.SetTarget(null)` 确定性模拟身份退役，没有强制GC；因此不能据此宣称真实进程资源全部释放或消除所有泄漏。该回执仅是组件专项，不是第五正式EXE的方向键或鼠标拖动成绩。第五包随后已在同源DPI及重任务结束后按既有脚本完成独占复验，结果见下节，前四包历史保持原样。

## 第五包独占复验（ab0c8983，独立新成绩）

第五包 `ab0c8983d8c87851010f5ab9c61cf5d01846a5da`，manifest SHA256 `803f7fee1215cad2221b79a86ac000ffaf2f05cc6f440628d927bbcfca93b94b`。同源DPI回执exit0后，确认无其它自有产品窗口、testhost或重计算，复用第四包通用suite串行测试。原32首次 **32/32严格PASS**，未触发预设第二组；实际输入间隔中位124.970ms，输入至保留绘图P50/P95 **61.948/78.482ms**、最大93.412ms，32次均正确AB交替，无错目标、末帧及原片正确。原曝光完整链严格PASS，保存及两次重开一致。

原标准RC5为16/32；第五包达到32/32。第五包缓存弱身份修复后这组峰值没有显著下降，不能仅凭11项专项或本组测量宣称所有模块资源归零。曝光、色温较及时；高光每手势只观察到一次相邻探针变化，阴影约2.8–4.2次/秒，仍未达到实时流畅。详细新成绩及口径见 [03第五包附录](03_DARKROOM_PERFORMANCE.md)，原回执见 [第五包32键](evidence/interaction/release05/arrows-final01.json)、[第五包曝光](evidence/interaction/release05/exposure-final01.json) 和 [15手势汇总](evidence/interaction/release05/measurements.json)。保持800/1600代理及2GiB停止器，没有改原断言、强制GC、降精度或覆盖前四包失败。
