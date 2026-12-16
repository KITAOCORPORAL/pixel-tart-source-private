# RC8.2 专业二维节点交互

## 实际实现

本批在原生正式 `StudioNodeGraphView` 和原有编辑栈中实现，无另建节点引擎、无像素公式变更：

- Ctrl+单击多选/取消；Shift+空白拖动框选；Ctrl+A；选中集合整体拖动，松手只记一次撤销。锁定节点和输入/输出端点不会被移动。
- Ctrl+C/V 复制选中子图，包含参数、画笔蒙版及选中节点之间的内部边。所有新节点生成新身份，保持端口类型；粘贴默认与正式输出断开，明确提示手动接线，避免重复叠加调色。
- Del 批量删除，沿主输入（混合器 base）回接；不误将 layer 当主输入。锁定节点、锁定邻接关系及最后一个节点受保护。
- Ctrl+Z/Y 复用原有撤销/重做；右侧属性跟随当前节点，集合选择独立保存于画布交互。
- P 临时显示当前节点已有实际像素输出；Esc恢复。画面明确标注代理尺寸和“不影响配方或导出”。复用已有最大192px节点缩略输出，当前为浏览代理，尚非全分辨率单节点精绘。切照片、变体、参数、节点、隐藏页面时清除临时结果。
- 画布保持主图下方、胶片条上方，右侧当前节点属性；简易版复杂图继续使用38 DIP专业组，不展平复杂图。

## 验证

| 检查 | 结果 | 本机证据（不上传照片和工程） |
|---|---|---|
| Core 子图身份/深拷贝/锁定/删除主路 | PASS 3/3 | nodes/core01/run.trx |
| WPF Ctrl选择、框选、多节点移动、粘贴删除单步撤销、旧缩放 | PASS 2/2 | nodes/wpf07/run.trx |
| 原正式服务保存复制后的蒙版子图 | PASS 1/1 | nodes/producer07/run.trx |
| 独立进程重开，完整配方和输出像素摘要相同，临时预览不改变配方/正式像素，过期预览清理 | PASS 1/1 | nodes/reopen08/run.trx |
| Release WPF测试工程构建 | PASS，0错误、422警告 | nodes/build08.log（共享工作树当时状态，不作为最终整包警告数） |
| 离屏原生WPF截图目视 | PARTIAL | nodes/subgraph02/node-preview-OFFSCREEN.png，画布/属性/提示位置正确；不替代最终EXE实体鼠标拖线与DPI验收 |

以上跨进程使用120×80合成图，不冒充Sony RAW验证。复制后离线节点无输出缩略图属预期；超出画布可用平移/缩放查看。

旧指定失败调查：`ExistingColorToolsGroupAndMaskUseSelectedNode` → `IndependentReopenRetainsSelectedToolsGraphAndPixels` 和 `FrozenStageIdentitySurvivesSelectionWindowAndReshoot` → `IndependentStageReopen` 均在显式隔离输出根、生产与重开独立进程时分别1/1 PASS（nodes/home-producer01、home-reopen01、stage-producer01、stage-reopen01）。没有更改断言或对应产品逻辑。这是运行前提调查，不能覆盖全仓既有失败，也不能证明原失败环境已修复。

## 开源依据与限制

编码前读取固定提交的 Blender clipboard/selection、Natron NodeGraph 和许可证；引用与内容摘要见 evidence/nodes/research.json。只复用选中子图内部边、独立选择集合的设计原则，无GPL源码复制、无新运行依赖。Resolve官方页面仅部分读到，209MB手册下载超时，不算完整读。

待后续：完整EXE实体输入/高DPI、真实授权RAW子图回放、全分辨率单节点精绘、复制粘贴后的更智能布局和分组界面。现阶段不能宣称30项节点功能全部完成。

## 后续集成与重开修复

`a5307e4a` 将两个同义入口拆开。Alt+P 从当前调色节点上游分出第二路，菜单可选 3 至 8 路。各分支只处理同一输入，各自走原有蒙版、限定、旁路和节点强度。为了保持原生图 V2 和旧编辑器兼容，N 路用 N−1 个有序、可手工重连的二输入 GraphMix 表示，默认 Normal，第 i 路的合流强度为 1/i，此时输出是各路结果的等权平均。修改某合流点的模式、蒙版或强度会改变相关分支占比。没有新增一个带任意端口数的节点类型。硬上限 64 节点，单步撤销整个创建操作。保留原来“并行 / 图层混合”工具库快捷入口供既有配方使用。

Alt+L 从当前节点的输出建立上层，基底直接进入 base，上层经新增调色节点后进入 layer，默认 Normal 强度 1。继续沿用 `base + amount × (blend(base, layer) − base)`，原来的两个菜单现在产生不同的有向图。支持原线性图五种混合。`b2c71aa9` 恢复无输入时的旧混合保护，有实际编码照片且适用时才显示其余四种模式。`1b17824a` 新增 H/S/Y 组合限定，见 [控件验证](evidence/qualifier/UI_ACCEPTANCE.md)。

专项首轮扩测发现空工作台也显示扩展混合，`OrdinarySrgbCompositeEditsApplyButUnsupportedDomainsAndLocksStayProtected` 失败。修正作用域后原测试和 CMS 24 项全过。第二轮漏提供真实相机页面截图输出，1 项未执行。补全后 [34 核心、27 WPF 均通过](evidence/tests/graph-integration.json)。含两个旧重开用例及新增子图重开。`0fef0166` 在没有上游产物或生产与读取共用 testhost 时另起独立 testhost 执行原生产方法，确认唯一匹配 TRX 成功，保留原 PID、配方、蒙版和像素断言。独立路径实际创建 3 个写入进程，旧夹具未覆盖。此改动修复了测试前提，不是为照片重写数据。

## 选区显示及保留问题

`6850cab3` 区分无法评价的选区与真实空选区。专业组旁路、组强度为零、节点没有通往输出的连接时，界面说明原因且不提供黑色检查图。恢复有效路径后重新显示实际选区。两项真实控件测试通过，取消对话框前后配方和 CPU 区域计算一致，见[单独回执](evidence/qualifier/matte-fix.json)。

V1 在通道跨度不超过 1e-6 的极暗像素上把色相记为 0°，仍可能保留饱和度，近黑绿色有误入红色范围的风险。为保留已存配方外观，此次没有改变旧公式。下一版应独立验证极暗区和相机噪声输入，按版本启用修正。粘贴后的子图仍有重叠或局部超出可见区域的情况。专业色轮的完整场景线性迁移和全分辨率单节点精绘未完成。
