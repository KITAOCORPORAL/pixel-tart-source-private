# A7M4 全画幅竖拍交付

在公司台式机双击「打开光镜 A7M4 竖拍交付示例」。窗口打开时活动照片是竖片 B，客户徽标只在 B 上。摄影师手工勾的是横片 A，B 的当前主变体为「摄影师暗版」，照片信息仍列出客户确认的「客户送选纹理亮版」。示例位于 `E:\Kitao-IsolatedRuns\company-sony-portrait-20261210\a7m4-verified`。普通 Windows x64 自包含 Release 的产品源码为 `934d02058fc32ed0edd6f584549b2efd46f248c9`。双启复用了同一普通窗口和专属服务。三个实际加载映像均通过摘要核验。[桌面入口验收](entry/SHORTCUT_RESULTS.json) · [构建身份](BUILD.json)

## 摄影师、客户和成片看到的范围

普通归片页从两张同名 `FRAME.ARW` 原件新建隔离项目。横片 A 在胶片条评为四星，竖片 B 为五星，关闭重开后星级与照片身份均能读回。两张均为 Sony ILCE-7M4，APS-C 拍摄关闭。A 的 EXIF 方向为 1，B 的方向为 8。横片来自 raw.pixls.us 的 CC0 图库。竖片为 Ryan Breitkreutz 拍摄的 `DSC07126.ARW`，经 Signature Edits 授权。两张 Bayer 原件的 `BitsPerSample` 分别为 14 和 12。[样片标签、来源、许可和 SHA-256](SOURCES.json) · [归片、首帧与评级](UPPER.json)

在适合窗口、原尺寸输出的实测设置下，B 的胶片条、调亮后的暗室、Chrome 客户卡片、全幅 JPEG 与 TIFF16 都保留了同一幅构图。原始栅格为 7040×4688。光镜使用 LibRaw 可见区 7028×4688，按方向 8 旋正得到 **4688×7028**。相机另外记录的 DefaultCrop 是 7008×4672。核验以光镜实际显示区域为准。塔尖仍贴近上边，左侧屋檐、右侧树和蓝色装饰、底部台阶及栏杆均在相同位置。八种方向映射和贴边纹理检查支持此结论。在客户页实际 147×220 的绘图区，左边缘最佳匹配相差一个显示像素，其余三边为零。暗室、胶片条和全幅 JPEG 的四边均为零。成片 JPEG 和 TIFF 均标记方向 1，含相同 sRGB ICC。[构图对照](COMPOSITION.png) · [配准数值与客户页尺寸](COMPOSITION.json)

浏览器客户在锁定修订 r5 时只选 B 的 +1.25 EV 亮版。摄影师随后另存 B 的 −1.50 EV 暗主变体。第一次客户导出、整个程序关闭重开后的客户导出，以及手工只勾 A 后的客户导出，均与确认前同配方的亮版 TIFF 全幅 RGB16 完全相同。主变体两次导出也彼此一致。亮、暗成片的标准化预览 RGB8 平均相差 62.98 级。最终两张 JPEG 与旧编码器处理同一中间图的文件和解码 RGB 逐字节相同。上一轮横图还在本候选的独立项目中重新走通四个普通进程，七份 TIFF 的完整文件、RGB16、ICC、方向、尺寸和位深逐项匹配 full08。[确认及七份 TIFF 回执](DELIVERY.json) · [JPEG 对照](final-jpeg/results.json) · [旧横图回归](LANDSCAPE.json)

| 打开成片 | 对应操作 |
| --- | --- |
| [客户亮版 JPEG](<E:/Kitao-IsolatedRuns/company-sony-portrait-20261210/a7m4-verified/jpeg-confirmed/FRAME_仿色.jpg>) | 当前主变体已变暗后，重开导出客户所选照片 |
| [客户亮版 TIFF16](<E:/Kitao-IsolatedRuns/company-sony-portrait-20261210/a7m4-verified/second/FRAME_仿色.tif>) | 同一张 B、同一客户冻结版本 |
| [摄影师暗主 TIFF16](<E:/Kitao-IsolatedRuns/company-sony-portrait-20261210/a7m4-verified/reopen-main/FRAME_仿色.tif>) | 重开后导出主变体 |

## 内存峰值和可复现的修复

旧 full08 的约 24 MiB 余量出现在 PID 50072 首次导出客户 TIFF 时，私有字节为 2,122,248,192 B，余 24.066 MiB。同样两张旧横图和七种 TIFF 输出在本包重新跑过，最高私有字节降至 1,720,569,856 B。此次 A7M4 横竖片的正式项目有六个普通进程，退出码全为 0。PID 17820 导出首份客户 TIFF 时达到 Windows 工作集高水位 2,045,325,312 B，余 97.43 MiB。该进程随后的关窗阶段达到私有字节峰值 2,051,858,432 B，余 91.20 MiB。[完整阶段表、同窗实测与持有对象](MEMORY.md) · [可复算数据](STAGES.json)

目标和编辑器最后一次图像对象状态变更距私有峰值 44.09 秒。当时两张全尺寸 float32 RGB 主图各占 395,367,168 B，B 的编辑器引用复用了 B 的主图。另有编辑代理和显示位图。进程采样早于守卫峰值 3.14 毫秒，读到了相同的私有字节。原生编解码暂存与等待 GC 的对象未逐一计量。

| 实际断点 | 已验证的修复 |
| --- | --- |
| 旧版在两张全幅 A7M4 进入暗室时越过私有字节守卫，重开后的活动 RAW 缩略图也可复现空白 | 从原生 RGB48 直接生成正向浮点主图。同一原片切换变体时复用编辑代理。重开用现有主图恢复原图及调整后的缩略图。每张 A7M4 省去 197,683,584 B 托管 RGB48 数组，逐 float 数值和元数据与原路径一致。 |
| 准备送选 JPEG 时在第一个代理越过守卫 | WIC 处理已准备的 TIFF 时保持输入流开放，按需取像素直至写完。新旧编码的 JPEG 和解码 RGB 一致。[代理回归](proxy/REPORT.md) |
| 中间版 `5d0ca1a9` 的正式客户 JPEG 在写完中间 TIFF 后触发两项守卫，未产生成片 | 对不透明且 ICC 与输出 sRGB 精确匹配的 RGB48 中间 TIFF，保留原来的方向处理与 8 位量化顺序，通过现有 JPEG95 编码器直接输出。相同竖片客户 JPEG 进程的私有峰值从 2,169,585,664 B 降至 1,505,140,736 B，系统工作集峰值从 2,168,152,064 B 降至 1,440,854,016 B，成片写入后退出 0。[完整 JPEG 回归](final-jpeg/REPORT.md) |

另有一份公司内部 A7M4 竖片使用 Sony Lossless Compressed RAW 2（15 位、三通道 YCbCr）。最终包的 LibRaw 0.21.1 只读打开该文件返回 −2，这种编码仍不能走本轮交付路径。普通窗口采用独立 Windows 桌面的定向输入，客户页使用桌面 Chrome；本轮未验 iPhone Safari、实体快门和物理鼠标手感。[打包解码器及读回结果](BUILD.json)

## 复跑本例

将两套合法样片副本、独立参考图和清单放入同一来源目录，布局与 `SOURCES.json` 一致。`$case` 为尚不存在的新目录，`$package` 为本次普通包。`$env:PYTHONPATH` 指向已安装 Playwright 的验证环境。守卫从进程启动持续采样到退出。原始回放、守卫停点和未完成的中间项目保留在公司机。正式六段只读取 `a7m4-verified` 的同一套原件和实际产物。

```powershell
$env:SONY_COMPOSITION = '1'
$env:SONY_MEMORY_PROFILE = '1'
$desktop = 'docs/validation/company-sony-raw-delivery-20261209/desktop'
$evidence = 'docs/validation/company-sony-portrait-20261210'
& "$desktop/run.ps1" -Root $case -Product $package -Sources $sources -Service $server -Sdk $sdk -Phase full
foreach ($mode in 'manual-tail','customer-jpeg','control-jpeg') {
    & "$desktop/manual_tail.ps1" -Case $case -Product $package -Sdk $sdk -Mode $mode
}
python -B "$desktop/verify_upper.py" $case "$case/UPPER.json"
python -B "$desktop/../delivery/verify.py" $case "$case/DELIVERY.json"
python -B "$evidence/composition.py" $case "$case/readback" --sources "$evidence/SOURCES.json" --jpeg "$case/jpeg-confirmed/FRAME_仿色.jpg" --jpeg-a "$case/jpeg-a/FRAME_仿色.jpg" --jpeg-baseline "$evidence/final-jpeg/results.json"
```
