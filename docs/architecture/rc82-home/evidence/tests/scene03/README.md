# 普通 Release 实际 RAW 曝光节点与旧场景断言

状态：**正式 PV8 节点补验 PASS，旧 SceneExposureV1 原失败保持 FAIL。** 使用第三候选 `d5f856a8d6bebf41e4a9148be0aac1747d397f71` 的 tests03 普通 Release 生产程序集，未修改产品或旧测试，也未开启研究、UiReview、WholeAppDiagnostic 或 ExposureBrushCandidate。本项是隔离辅助宿主操作真实产品 ViewModel、WPF 页面及正式全幅导出接口，不冒充普通EXE鼠标全流程。

## 旧 NullReferenceException 的最窄根因

[原失败](legacy-failure.json)绑定 tests03 完整WPF TRX，原用例314.0307ms失败。`tests/RAWSelectionAssistant.WpfTests/R53HomeSceneWorkspaceTests.cs:17` 使用3字节 synthetic.cr3 和注入解码器，先设置 `vm.SceneLocalExposureEv=-1`，随后立即访问 `target.RawDefinition!.SceneExposure!.Mask`。普通生产构建中：

- `src/RAWSelectionAssistant/ViewModels/ReferenceColorWorkspaceViewModel.RawLocal.cs:63` 的 CanEditSceneExposure 恒为 false；74–77 行的 SceneLocalExposureEv setter 在未定义 WHOLE_APP_DIAGNOSTIC 时为空。
- 同文件79–82行 BindSceneExposureMask 也受相同编译门禁。不是可用正式节点的画笔入口。
- `src/RAWSelectionAssistant.Core/Services/Projects/ProfessionalRawPipeline.cs:23` 的 SceneExposure 为可空、默认 null；普通 setter 不建立它。
- `src/RAWSelectionAssistant/RAWSelectionAssistant.csproj:140` 仅显式 WholeAppDiagnosticBuild 才定义该常量；tests03 回执 `customBuildConstants=false`。

因此该首个确定为空的解引用在后续画笔、锁定、撤销、缩图、变体及重开断言之前抛空引用。TRX只有lambda状态机堆栈、没有精确IL行号；此位置为源合同确定的首个空值解引用，不宣称调试器实捕。换A550/A330不能改变普通构建门禁。原FAIL未改成跳过或通过，本补验不冲抵全仓88失败。

## 实际 RAW 补验

原有证据只覆盖普通PNG蒙版生命周期、RAW限定器及旧图全幅数值，未找到同一真实RAW的此完整节点生命周期，因此新增隔离补验。A550副本 SHA-256 `5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd`，4608×3072。只访问已有授权隔离样张，副本前后摘要相同，不访问私人图库。三个实际加载生产程序集与 tests03 candidate.json 摘要逐一匹配，[绑定](binding.json)。发布包构建与tests03可能因构建路径不同而二进制不同，本补验明确使用后者同源正式组件。

[写入结果](write.json)通过：

- 从真实RAW建立正式 PV8 线性sRGB D65变体，CanEditSceneExposure仍为false。
- 基础曝光设为+0.7EV，实际预览像素摘要改变；添加一笔两点局部笔刷，半径0.15、羽化0.5、流量0.8、密度1，实际图片再发生变化。
- 锁定拒绝改参和追加画笔；解锁保留配方；反选改变配方；Undo/Redo恢复对应完整配方，Undo后预览像素逐字节相同。
- 当前节点输出及蒙版缩图存在，蒙版宽高比与1.5原片一致。
- 新变体更改曝光后返回原变体，配方和预览像素完全恢复；保存工作文件。
- 调用真实PhotoGradePageView生成原生WPF图，已实际查看照片、曝光0.7、蒙版缩图及胶片条；安全图片仅本机保留，不入Git。
- 正式 ProfessionalRawExport 输出4608×3072 TIFF16，随后正式 Inspect 逐像素验证最大误差0，保留ICC及方向合同。

[第二独立进程重开](reopen.json)通过：新runtime、不同PID读取同一工作文件，当前变体、完整配方、预览像素逐字节一致。再次正式TIFF16导出与首份完整文件 SHA-256 均为 `724f939ef678f5e5a053763a1415a9348284586dc2b3eba79806f84b8de81c95`，源副本不变。此相等是本产品自身保存/重开/导出一致性，不是C1、物理相机标定或外部色彩真值对照。

[写入守卫](write-guard.json)：20.500秒、私有采样峰1137770496字节、工作集采样峰1162973184字节；[重开守卫](reopen-guard.json)：10.953秒、私有575528960字节、工作集619593728字节。均exit0、无2GiB停止、无强制GC；write.json 中的 privatePeakBytes 实际为收尾时读数，峰值结论以守卫为准。两个非输入桌面阶段均已退出。

## 设置失败及复验范围

[辅助设置失败](setup-failures.json)完整保留：第一次直接搬发布依赖的辅助EXE未进入有效工作，核实其唯一进程归属后正常请求退出再结束自有辅助进程；第二次runtime路径不同拼写被辅助合同拒绝；第三次缺tests03原生目录使RAW加载拒绝。修复仅限辅助宿主复制正确的win-x64原生依赖、路径规范化及明确同源组件绑定，未调整产品、输入、像素断言或旧用例。最终辅助构建0警告0错误。没有用这些设置失败证明产品损坏或已修复。

可重复工具 [SceneProbe.csproj](SceneProbe.csproj)、[Program.cs](Program.cs)、[run.ps1](run.ps1)要求新输出目录、固定源摘要、源绑定生产组件、独立桌面和原2GiB保护。不能覆盖已有成片。局限：仅一张A550、一笔画笔、一个基础曝光节点及一个工作域；未测实体画笔、复杂蒙版实时帧率、所有混合模式/限定器、GTX1650或客户冻结版本。
