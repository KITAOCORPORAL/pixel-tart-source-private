# RC8 家用 GPU 与桌面入口

## 第一候选 fa2c68c5

本节仅对应 `fa2c68c5842abdeaf9f9434e259c555b4e363504`。后续产品修复后应另列版本，不把本节升级为下一候选成绩。设备实查 i7-14700KF、约64GB、RTX5060Ti 16GB，当前 NVIDIA 驱动610.88。ComputeSharp报告专用容量16,829,644,800字节，ULTRA档，设备创建和DX12自检通过。程序回执中的DriverVersion字段为空，不以空字段推断驱动未知。

### GPU实际计算及误差

普通自包含发布目录七份组件逐一核对后，用已授权 A550/A330 原片副本、相同冻结变换运行。脚本沿用 [RC7真实组件探针](../rc7-company/evidence/gpu/run_gpu.py)，输入摘要和处理设置见[绑定](evidence/color/release01/binding.json)。并发存在其他构建或验收，**本节用于设备、执行、回退和数值核验，非独占性能结论**。计时终点为WPF冻结位图，不含Dispatcher、实际绘图或显示器扫描。旧探针date字段写死2026-12-14，原样保留，不能据此当作本次执行日期。

|最长边|CPU像素 ms|GPU像素 ms|上传 ms|主机计算调用 ms|读回 ms|CPU至位图 ms|Auto至位图 ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|11.70|6.22|2.46|0.24|0.59|23.57|18.14|
|800|74.39|27.79|9.69|0.99|2.69|78.72|35.21|
|1600|271.37|77.83|28.52|2.48|9.25|294.30|99.75|

像素列为五次暖运行中位，位图为各模式四次中位，独立区间不能相加。设备创建284.88ms，两图解码708.91/472.17ms，分析43.52ms另计。首次320 GPU像素19.61ms比CPU12.49ms慢，保留冷开成本。[逐次数据](evidence/color/release01/preview.json) · [汇总](evidence/color/release01/summary.json)

4608×3072全幅单对CPU2216.29ms、Auto1439.75ms，编码201.36/192.73ms。float通道绝对差均值8.55×10⁻⁸、最大7.23×10⁻⁶，非有限值0。TIFF16逐像素完全一致比例98.3282%，所有通道最大1码；方向与ICC状态相同，探针两份ICC均为空，不等于已验证客户ICC交付。[全幅](evidence/color/release01/full.json)

独立阶段探针的全幅hash与上述GPU结果相同，像素968.93ms，CPU分类184.07ms、上传161.15ms、主机计算调用39.96ms、读回51.07ms，位图119.86ms，合计1088.79ms。该独立运行不替换前一会话时间。[分段](evidence/color/release01/stages.json)

|子进程|私有峰 MiB|OS工作集峰 MiB|PID专用显存峰 MiB|PID共享显存峰 MiB|退出|
|---|---:|---:|---:|---:|---:|
|预览|1309.64|1277.46|26.89|33.46|0|
|全幅|1125.16|1113.34|26.90|33.46|0|
|分段|869.05|883.33|26.90|33.46|0|

[预览守卫](evidence/color/release01/preview-guard.json) · [全幅守卫](evidence/color/release01/full-guard.json) · [分段守卫](evidence/color/release01/stages-guard.json)。内存采样约20ms、显存约200ms，可能漏短峰。三个进程均低于各自2GiB门槛。未人为耗尽物理显存或重置驱动。后端不可用、派发失败、分配失败三项模拟均回CPU，float逐位相同；预取消CPU0.505ms、Auto0.131ms，在途GPU0.565ms在瓦片边界响应。正式GPU路径仍限Match V4 Beta encoded sRGB，线性PV8仍CPU，线性sRGB／ProPhoto／ACEScg等在此GPU入口拒绝。

### 本机独立入口

已创建桌面「光镜 RC8 工作流版」，使用第一候选普通自包含EXE与全新 `GuangJingRC8WorkflowWorkbench` 私有runtime。既有55个快捷方式摘要均未变，包含RC4/5/6。安装器复用已有启动器，入口本身无测试hook、无服务、无2GiB回归停止器。实际.lnk打开工作台、通过关闭按钮正常退出2295.13ms、活动回执退役。[启动摘要](evidence/color/release01/entry-summary.json)

第一次以Win32 PrintWindow抓图返回空或缺少可辨内容，新增校验正确拒绝为FAIL。失败后旧工具的CloseMainWindow未使进程退出，按原启动回执核对完整EXE、父进程、创建时刻及唯一私有桌面后，向该桌面属于该进程的窗口定向发送WM_CLOSE，正常exit0且无强杀。第二次尝试被仍活动回执拒绝，未另开程序。第三次使用原无截图EntrySmoke完整通过。旧失败及关闭尝试均保留本机，不替换为成功。

新入口运行库SQLite完整性、外键检查通过，Projects、ProjectSources、ShootBookings、TetherSessions、TetherAssets、FinanceTransactions均0行。首次烟测创建空库，第三次复验该库已存在，不称第三次首次创建。

原生工作台图片使用**独立新runtime、相同普通EXE和只读WPF捕获hook**另行生成，未改变视觉树或输入参数。实际查看工作台、左侧模块、日历和空任务区域，未加载私人照片。该次正常关闭2202.20ms。[捕获回执](evidence/color/release01/capture.json)；图片只留本机，不提交Git。普通桌面快捷方式仍不包含捕获hook。

### 更新及回退

新包尚未切换。已准备 `evidence/release/update-workbench.ps1`，需原包、上次PASS烟测、当前profile与快捷方式摘要完全一致且无活动回执才更新；预先备份RC8快捷方式和profile，原包与用户运行库保留，其他55个入口摘要不变。任何用户修改或身份不明都拒绝覆盖。更新后再从实际.lnk复验。回退先正常关窗，按该次备份还原RC8入口与profile即可，不能用旧软件覆写唯一新项目。

## 旧Scene测试诊断

原 `R53HomeSceneWorkspaceTests.SceneMaskSnapshotLockUndoVariantReopenAndThumbnails` 在普通Release的空引用仍保留。定位到它写入 `SceneLocalExposureEv=-1` 后立即解引用 `RawDefinition.SceneExposure!.Mask`，但该set及BindSceneExposureMask属于 `WHOLE_APP_DIAGNOSTIC` 条件路径，普通Release CanEditSceneExposure=false，无实际写入；不存在SceneExposure因此触发空引用。不是PV8域转换丢失。没有放开产品guard，没有删除旧断言或改变执行条件。

另加独立正式节点/蒙版回归验证当前可用路径：曝光节点参数、空间蒙版、锁保护、撤销重做、变体往返、保存重开、输出及蒙版缩略图、原片摘要。在同一普通Release私有桌面进程中，旧Scene **FAIL**、新增产品用例 **PASS**，各自保留，不抵消原全量失败。此诊断开发用例尚不是已冻结第一候选的包验收。

## 第二候选 894aef8a（当前桌面入口）

正式自包含第二候选为 `894aef8a29b983bef6a182fa30e0b476027dbc85`，包SHA-256 `25538fdc8d11582e729d419339d15f19a8b8d805dbaf456108a4c7c3b9abfe08`。第一包和上节全部证据保留。

### 入口与真实画面

只更新由本轮创建且已经核验的「光镜 RC8 工作流版」。更新前再次核对第一候选清单、四组件、旧profile、启动器、原快捷方式SHA-256与无活动实例；旧链接和profile先备份到本机 `entry04/backup`，启动命令、参数、工作目录与描述保持不变，只更换候选路径／指纹和图标。旧55个快捷方式摘要逐一未变。

首次 `File.Replace` 因外部备份路径返回删除失败，核对原profile仍与备份逐字相同，未继续盲目替换。随后检查唯一同目录临时profile的第二候选身份与组件、无活动回执，改用同目录 `os.replace` 原子发布，备份保留。该次异常不记为正常脚本一次成功。

普通实际.lnk启动工作台、通过关闭按钮正常退出 **2311.27ms**、exit0、active回执退役，无捕获hook、无服务、无回归内存停止器。运行库SQLite完整性及外键检查通过，六张业务表仍为0行。[第二候选入口核验](evidence/color/release02/entry-summary.json)

另使用完全独立的新runtime和相同普通EXE，以只读WPF捕获hook取实际工作台画面，实际目视确认左侧模块、日历、空项目及任务状态均可见；正常关闭2223.06ms，exit0。[画面与版本摘要](evidence/color/release02/capture.json)。图片在本机 `entry-capture02/run/workbench.png`，未进Git。普通桌面快捷方式不含该hook。

### 第二候选 GPU 功能与数值复验

同一授权A550/A330、同一设置、同一TransformHash。七组件与第二候选清单一致。当前存在其他构建与回归负载，保留实际时间，**只作同次CPU/GPU相对观测及功能一致性，不称独占吞吐或与首包净性能比较**。[绑定](evidence/color/release02/binding.json) · [完整预览](evidence/color/release02/preview.json) · [汇总](evidence/color/release02/summary.json)

|最长边|CPU像素 ms|GPU像素 ms|上传 ms|主机计算调用 ms|读回 ms|CPU至位图 ms|Auto至位图 ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|21.10|6.98|2.28|0.26|0.67|32.52|20.00|
|800|117.33|33.94|9.89|0.93|2.88|134.98|45.93|
|1600|468.80|104.39|31.44|2.83|9.96|478.71|130.27|

设备创建429.22ms、两图解码879.24/640.16ms、分析52.17ms另计。全幅单对CPU3900.27ms、Auto1198.78ms，TIFF16编码334.42/350.02ms。float均值8.55×10⁻⁸、最大7.23×10⁻⁶；98.3282%像素逐位一致，最大1码；两份成片、GPU完整float及冻结变换摘要均与第一候选一致。探针两份ICC仍为空，不外推客户色彩管理。[全幅](evidence/color/release02/full.json)

独立阶段探针还原同一GPU全幅摘要，像素1744.02ms，CPU分类463.64ms、上传195.61ms、主机计算调用19.41ms、读回64.72ms，位图204.50ms，合计1948.52ms。各段独立计时，不相加冒充首会话；WPF实际绘制未计。[分段](evidence/color/release02/stages.json)

|子进程|私有峰 MiB|OS工作集峰 MiB|PID专用显存峰 MiB|PID共享显存峰 MiB|退出|
|---|---:|---:|---:|---:|---:|
|预览|1307.73|1271.96|23.89|31.46|0|
|全幅|1124.11|1105.97|26.90|33.46|0|
|分段|868.26|861.84|26.89|33.46|0|

[预览守卫](evidence/color/release02/preview-guard.json) · [全幅守卫](evidence/color/release02/full-guard.json) · [分段守卫](evidence/color/release02/stages-guard.json)。三个模拟故障均退回CPU且逐位相同；预取消CPU0.642ms、Auto0.185ms，在途GPU0.715ms，仍以瓦片边界返回。设备重置及真实耗尽显存未做。PV8三工作域继续CPU，不把本专项写成全线性GPU化。

第二候选更新后，回放脚本改用 `publish-profile.py` 的同目录原子发布，逐项核对原profile备份、两个包的身份及当前二进制，拒绝活动实例和不属于本入口的临时路径。该helper在全新隔离profile副本中执行通过，原备份保留且临时文件退役；没有再次改桌面入口或把该脚本回放混入普通窗口成绩。

## 第三候选 95197d45（历史入口）

正式自包含第三候选 `95197d45c389fa1646640fc3bdf62864ac3637ac`，包SHA-256 `142dc16c890dfada163804abea5f8ef2adddc1842ab90707b84e0a59126aaca6`。前两候选完整保留。此次节点、GPU、入口、画面和恢复按顺序执行，但仍与其他全仓/DPI验收并发，**不是独占性能测量**。

第三次更新脚本按上一候选PASS摘要核对当前profile/四组件/启动器/快捷方式，备份第二版链接和profile，同目录原子发布新profile，只更新RC8图标。真实.lnk一次成功打开普通工作台、通过关闭按钮正常退出2310.01ms、exit0、active退役，无hook/服务/回归停止器。旧55个入口摘要未变，第二包仍完整保留；新运行库六表仍0、SQLite完整性和外键通过。[第三版入口](evidence/color/release03/entry-summary.json)

另以独立新runtime、相同普通EXE和只读WPF捕获hook生成第三版工作台真图，已实际目视，正常关闭2289.94ms、exit0。[第三版画面来源](evidence/color/release03/capture.json)。图片仅本机 `entry-capture03/run/workbench.png`，普通快捷方式无hook。

### GPU功能复验

Match V4 Beta继续限encoded sRGB。七组件摘要与第三包一致，目标A550、参考A330、冻结变换不变。像素列为五次暖运行中位，位图列为各模式四次中位，主机计算调用不等于独立GPU时间戳；不计Dispatcher/画面扫描。与前两轮数字不作净版本性能归因。[绑定](evidence/color/release03/binding.json) · [逐次预览](evidence/color/release03/preview.json) · [汇总](evidence/color/release03/summary.json)

|最长边|CPU像素 ms|GPU像素 ms|上传 ms|主机计算调用 ms|读回 ms|CPU至位图 ms|Auto至位图 ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|13.77|5.71|1.98|0.23|0.60|22.53|17.40|
|800|66.88|21.51|8.34|0.97|2.52|79.70|35.48|
|1600|286.76|76.39|25.84|2.40|8.30|288.88|90.87|

设备创建292.30ms、两图解码702.97/485.17ms、分析42.88ms另计。全幅单对CPU2270.39ms、Auto1125.07ms，TIFF16编码219.42/199.23ms。float均值8.55×10⁻⁸、最大7.23×10⁻⁶；TIFF16 98.3282%像素逐位一致，最大1码。完整CPU/GPU文件与各自前两包hash一致，探针ICC均为空。[全幅](evidence/color/release03/full.json)

独立阶段探针还原相同GPU输出摘要，像素1001.63ms，分类199.87ms、上传172.37ms、主机计算调用15.84ms、读回59.33ms，位图119.23ms，合计1120.86ms。这是另一进程，不替换前次会话。[分段](evidence/color/release03/stages.json)

|子进程|私有峰 MiB|OS工作集峰 MiB|PID专用显存峰 MiB|PID共享显存峰 MiB|退出|
|---|---:|---:|---:|---:|---:|
|预览|1314.32|1276.88|26.89|30.46|0|
|全幅|1127.76|1112.84|26.89|30.46|0|
|分段|866.90|862.10|26.89|33.46|0|

[预览守卫](evidence/color/release03/preview-guard.json) · [全幅守卫](evidence/color/release03/full-guard.json) · [分段守卫](evidence/color/release03/stages-guard.json)。三个模拟故障CPU回退逐位等，预取消CPU0.538ms、Auto0.143ms，在途GPU2.803ms瓦片边界响应。双2GiB守卫未触发，显存采样可能漏短峰。PV8三线性工作域仍CPU，物理显存耗尽/驱动复位未验。


## 第四候选 dc96b27c（历史入口）

正式自包含第四候选 `dc96b27c1fdcc46e85fe0760115880e63cee28fe`，归档SHA-256 `4aea7bc9daa94d0def546a67206cd5c4f6ace85f49e7736724348e5f6616a49c`。入口更新按第三版profile、四组件、启动器、链接摘要及无活动实例核验后，先备份再同目录原子发布，只更新RC8入口图标和候选身份。真实.lnk一次打开普通工作台，正常关闭2313.13ms、exit0、active退役，无hook、服务或回归停止器。旧55个入口摘要未变，前三候选保留，六表仍0、SQLite完整性和外键通过。[第四版入口](evidence/color/release04/entry-summary.json)

另以独立新runtime、相同普通EXE和只读WPF捕获hook生成工作台真图，已实际目视，正常关闭2202.34ms、exit0。[画面来源](evidence/color/release04/capture.json)。图片仅本机 `entry-capture04/run/workbench.png`，普通快捷方式无hook。

### GPU功能复验

七组件绑定第四包，A550/A330副本摘要不变，RTX5060Ti设备创建及DX12自检通过。冻结TransformHash与第三版相同；以下为全量/DPI并发下的观测，不作版本净性能结论或实际屏幕帧时序。像素列为五次暖运行中位，位图列为各模式四次中位；主机调用不等于独立GPU时间戳。[绑定](evidence/color/release04/binding.json) · [逐次预览](evidence/color/release04/preview.json) · [汇总](evidence/color/release04/summary.json)

|最长边|CPU像素 ms|GPU像素 ms|上传 ms|主机计算调用 ms|读回 ms|CPU至位图 ms|Auto至位图 ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|11.63|5.67|1.93|0.21|0.50|22.98|16.53|
|800|72.60|39.55|7.88|0.78|2.36|80.90|32.30|
|1600|287.05|73.99|23.94|2.16|7.70|297.15|97.73|

设备创建263.01ms、两图解码647.14/466.96ms、分析29.13ms另计。全幅单对CPU2323.09ms、Auto1199.97ms，TIFF16编码205.18/227.77ms。float均值8.55×10⁻⁸、最大7.23×10⁻⁶；TIFF16像素98.3282%逐位一致、最大1码。CPU/GPU完整TIFF与前三包各自摘要完全相同，ICC均为空。[全幅](evidence/color/release04/full.json)

独立阶段探针还原相同GPU输出摘要，像素950.80ms、分类198.66ms、上传155.73ms、主机调用16.22ms、读回51.38ms、位图116.68ms，合计1067.49ms；另一进程，不替换前次会话。[分段](evidence/color/release04/stages.json)

|子进程|私有峰 MiB|OS工作集峰 MiB|PID专用显存峰 MiB|PID共享显存峰 MiB|退出|
|---|---:|---:|---:|---:|---:|
|preview|1315.73|1280.60|26.89|30.83|0|
|full|1128.70|1113.42|26.89|30.46|0|
|stages|867.91|861.71|26.89|31.46|0|

[预览守卫](evidence/color/release04/preview-guard.json) · [全幅守卫](evidence/color/release04/full-guard.json) · [分段守卫](evidence/color/release04/stages-guard.json)。三个模拟故障均逐float回退CPU相同；预取消CPU0.588ms、Auto0.151ms，在途GPU0.856ms瓦片边界响应。双2GiB守卫未触发，显存采样可能漏短峰。Match V4 Beta继续限encoded sRGB，PV8三个线性工作域仍CPU；真实驱动复位及耗尽显存未验。原探针date字段固定2026-12-14，此处以第四候选来源绑定区分实际复验。

本次首次GPU启动在import阶段发现当前Python无psutil，未启动GPU进程；依赖仅放全新本机 `gpu04-deps`，固定psutil7.2.0并仅给后续子进程设置PYTHONPATH，未安装全局、未修改产品依赖或系统策略。随后原脚本完整通过。


## 第五候选 311c220b（当前入口）

正式自包含第五候选 `311c220b0759be854390d9c27ddaf1a89dfbf982`，归档SHA-256 `4767ec1f95b72b1d788ad68673d24556903facfda4809dc5c2db104e2a52782d`。按第四版profile、四组件、启动器、链接摘要及无活动实例核验，备份后同目录原子更新RC8入口，55旧链接逐一不变，前四候选保留。真实.lnk普通无hook/服务/回归停止器，一次打开工作台、正常关闭2313.21ms、exit0、active退役；SQLite完整性/外键、六表0通过。[第五版入口](evidence/color/release05/entry-summary.json)

独立新runtime的相同普通EXE，以只读WPF捕获hook生成工作台真图，已实际目视，正常关闭2203.30ms、exit0。[画面来源](evidence/color/release05/capture.json)。仅本机 `entry-capture05/run/workbench.png`；普通快捷方式无hook。

### GPU功能复验

七组件绑定第五包，A550/A330副本摘要不变，RTX5060Ti/DX12自检通过，TransformHash与前四包相同。复用本机既有psutil7.2.2目录，没有安装全局。以下有全量/DPI并发，不作版本净性能结论或实际屏幕帧时序；像素为五次暖运行中位，位图为各模式四次中位，主机调用不等于独立GPU时间戳。[绑定](evidence/color/release05/binding.json) · [逐次预览](evidence/color/release05/preview.json) · [汇总](evidence/color/release05/summary.json)

|最长边|CPU像素 ms|GPU像素 ms|上传 ms|主机计算调用 ms|读回 ms|CPU至位图 ms|Auto至位图 ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|11.63|5.62|1.77|0.19|0.53|24.28|17.13|
|800|73.03|20.57|7.84|0.72|2.72|79.74|33.42|
|1600|276.83|84.43|30.76|2.40|9.80|282.88|107.86|

设备创建271.05ms、解码634.43/458.23ms、分析31.01ms另计。全幅单对CPU2251.10ms、Auto1060.00ms，TIFF16编码190.43/227.65ms。float均值8.55×10⁻⁸、最大7.23×10⁻⁶；TIFF16像素98.3282%逐位一致、最大1码。完整CPU/GPU文件与前四包各自摘要完全相同，ICC均为空。[全幅](evidence/color/release05/full.json)

独立阶段探针还原相同GPU输出摘要，像素921.54ms、分类192.55ms、上传146.73ms、主机调用13.35ms、读回52.74ms、位图112.34ms，合计1033.89ms；另一进程，不替换前次会话。[分段](evidence/color/release05/stages.json)

|子进程|私有峰 MiB|OS工作集峰 MiB|PID专用显存峰 MiB|PID共享显存峰 MiB|退出|
|---|---:|---:|---:|---:|---:|
|preview|1309.18|1276.96|26.90|33.46|0|
|full|1127.00|1112.68|26.89|30.46|0|
|stages|866.68|861.65|26.90|33.46|0|

[预览守卫](evidence/color/release05/preview-guard.json) · [全幅守卫](evidence/color/release05/full-guard.json) · [分段守卫](evidence/color/release05/stages-guard.json)。三个模拟故障均逐float回退CPU相同，预取消CPU0.543ms/Auto0.155ms、在途GPU0.693ms瓦片边界响应。双2GiB守卫未触发，显存采样可能漏短峰。Match V4 Beta继续限encoded sRGB、PV8三线性工作域仍CPU，真实驱动复位及显存耗尽未验。原探针date字段固定2026-12-14，以第五候选绑定区分实际复验。
