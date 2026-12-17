# 第三包GPU复验

冻结 `a8032e1b0702ef40461ba08baf98c246e2dad93a`，正式包全853文件、ZIP和复制组件摘要通过；Core `74C0496FCE5A75B769A33E3A1257C0B78D446451DB32BCB6088CBE5CBCCD612E`，backend `FEB4D327DC5E4029DA49158434B362517C5F0CA925D1E9A44CFE0909431583F3`。输入仅授权A5504608×3072，原片SHA未变。无仓库修改，无用户进程操作。五尺寸独立进程exit0，原2GiB guard全部未触发；重负载结束已立即通知主代理。

## 自动路径：Preview实际调用

|长边|工作域|CPU Preview暖中位ms|自动Preview暖中位ms|自动backend调用/次|显式DX12暖Totalms|
|---:|---|---:|---:|---:|---:|
|320|LinearProPhotoD50V2|21.07|21.03|0|2.81|
|320|LinearSRgbD65|14.76|14.45|0|2.84|
|320|ACEScgAP1D60|13.13|13.10|0|2.60|
|800|LinearProPhotoD50V2|124.14|95.27|1|6.85|
|800|LinearSRgbD65|77.03|63.36|1|7.32|
|800|ACEScgAP1D60|80.03|63.44|1|7.10|
|1600|LinearProPhotoD50V2|299.05|242.10|1|19.21|
|1600|LinearSRgbD65|306.19|262.96|1|43.25|
|1600|ACEScgAP1D60|319.64|298.78|1|45.89|

暖中位取repeat1–3；每尺寸三域各4次Preview。自动320调用0走CPU，800/1600每次调用1。上表包含原ICC显示转换但不含WPF/Dispatcher/监视器；显式DX12列不等同自动总耗时。预览repeat0之前已完成15图验证，设备已暖；每进程真正冷启动在rows首图，不冒称preview首次是设备冷启动。

## 2560和全幅：仅显式Execute

|尺寸|工作域|首调用ms|暖调用中位ms|上传/dispatch/读回暖中位ms|块数|自动策略可接受|
|---|---|---:|---:|---|---:|---|
|2560×1707|LinearProPhotoD50V2|335.56|40.21|14.36/3.12/16.63|17|True|
|2560×1707|LinearSRgbD65|40.76|43.24|15.23/3.33/17.56|17|True|
|2560×1707|ACEScgAP1D60|40.33|40.63|14.44/3.06/16.76|17|True|
|4608×3072|LinearProPhotoD50V2|356.82|120.96|42.97/9.68/52.40|54|False|
|4608×3072|LinearSRgbD65|126.09|126.50|44.53/12.66/52.17|54|False|
|4608×3072|ACEScgAP1D60|125.24|209.73|70.24/17.03/94.40|54|False|

每次backend.Execute(graph.PreviewComputePlan!,input)；2560只证明eligible=true，未调用实际自动Preview。全幅14155776像素超自动6553600上限，eligible=false，仅强制实验；不宣称正式全幅GPU/导出支持。全幅直接master.Image.Rgb32，无ToArray整幅输入/CPU输出/差分排序；CPU每像素累积误差，含比较成本不可直接相除得倍速。三域的后两个首调用也已是暖设备。

## 误差、回退与资源

- 320档：私有峰972296192B，工作集776441856B，guard5.407s；exit0。
  15图（三域×五混合，带负/超白）maxAbs=1.90734863e-06，maxScaled=9.73235168e-07；非有限0；低预算32块。五类强制失败CPU逐值回退且输入不变，取消传播，预取消/在途取消均通过。
- 800档：私有峰1204408320B，工作集1028808704B，guard7.438s；exit0。
  15图（三域×五混合，带负/超白）maxAbs=1.90734863e-06，maxScaled=9.73235168e-07；非有限0；低预算32块。五类强制失败CPU逐值回退且输入不变，取消传播，预取消/在途取消均通过。
- 1600档：私有峰1331765248B，工作集1209167872B，guard14.219s；exit0。
  15图（三域×五混合，带负/超白）maxAbs=1.90734863e-06，maxScaled=9.73235168e-07；非有限0；低预算32块。五类强制失败CPU逐值回退且输入不变，取消传播，预取消/在途取消均通过。
- 2560档：私有峰883826688B，工作集854585344B，guard5.297s；exit0。
  三域×3调用，maxAbs=4.76837158e-07，meanAbs上限=3.9049991e-09，CPU/GPU非有限0；最差坐标/通道/相对差及全阶段见results-redacted.json。
- 4608档：私有峰1381015552B，工作集1344925696B，guard11.250s；exit0。
  三域×3调用，maxAbs=4.76837158e-07，meanAbs上限=3.92581577e-09，CPU/GPU非有限0；最差坐标/通道/相对差及全阶段见results-redacted.json。

强制故障是unavailable/allocation/dispatch/nonfinite/size的故障注入；不是实际拔GPU或耗尽物理显存。backend上传计时含缓冲分配、dispatch是原后端墙钟计时而非GPU timestamp。最大受控单块25166308B，不是驱动总显存。非独占，前中后全卡显存/利用率/功率采样保留于JSON，含未知背景，未动其他进程。未测GTX1650、WPF实际画面、UI帧率/延迟或新完整导出。

脱敏可入库相对路径建议（由主代理选择复制，不含照片/缓存/DB）：`evidence/gpu/candidate03/results-redacted.json`、`evidence/gpu/candidate03/REPORT.md`、`evidence/gpu/candidate03/summary.json`、`evidence/gpu/candidate03/probes-binding.json`。此目录仅数值/受控文件hash，无授权样本真实路径或像素。原始本机D工具run保留，不上传原片或GPU缓存。

独立探针编译各0错误0警告（preview0.95s/full0.96s）。320/800/1600进程首个15图验证的冷设备Total分别311.05/231.91/241.43ms；自动ICC float最大差2.98023224e−7。全卡显存使用6356–6409MiB，GPU利用采样峰39%、显存利用42%；不独占，不能把这些峰当本进程。
