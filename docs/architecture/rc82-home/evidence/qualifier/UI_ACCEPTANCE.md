# 组合范围限定原生控件验收

**PASS**。正式PhotoGradePageView右侧“范围”打开真实WPF窗口，包含H最短弧跨0、S上下界、线性Y上下界、各自羽化及整体反选。只读/锁节点不允许入口；预览从实际上游节点输入计算384长边黑白matte，并与笔刷相交，不使用已调色显示图反推，不临时修改产品配方。

使用已有授权A550副本，私有非输入Win32桌面，普通Release测试宿主，真实Button/Slider/CheckBox AutomationPeer。更改Hue358°/Radius80°/S下界.2后，matte有白/灰/黑权重，图片已实际目视。实际apply只产生一个撤销步骤；撤销/重做完整stack相同；只读与锁节点拒绝应用和预览；预取消向上传播；保存并重新加载完整PV8 stack一致。[最终回执](ui-result.json)

首次Toggle只触发IsChecked而非Click，改为Checked/Unchecked驱动，支持键盘/自动化同样刷新。第二次撤销通过AutomationPeer提交后断言过早，增加Dispatcher.ApplicationIdle等待，未改断言。第三1/1 PASS（16秒），第四补锁检查1/1 PASS（17秒）；历史均保留，[逐轮](ui-history.json)。正式WPF产品构建0错误4既有警告；含整个测试项目构建416/420警告是既有分析器噪声及新增Assert建议，不把测试警告伪报为产品警告。

照片/变体/stack/选中节点在弹窗打开时捕获，预览以取消和代次拒旧结果，应用前再核相同上下文及只读锁状态；关闭取消预览。应用前勾选V1版本，取消保持旧版本。位图只读、不加编辑节点，保存/撤销沿既有体系。高频小代理不等于全尺寸像素级空间滤镜验证；实体鼠标、跨屏DPI、独立最终EXE操作和全幅导出本项尚未执行，不能据测试宿主冒称通过。

真实截图只在本机 `qualifier-page04/page/qualifier.png`，不上传原片或位图。数学准入及旧图不变见[NODE_COMPARISON](NODE_COMPARISON.md)。
