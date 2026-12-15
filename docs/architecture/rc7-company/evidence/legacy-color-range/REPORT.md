# 旧版取样颜色编辑（ColorRange）实际 Release 回归

- 测试身份：冻结 RC7 普通 Windows x64 Release 包，源码绑定 `180a6c13060473bb6b33f9f81b41b64b9f79e306`。主程序和 Core SHA-256 由结果文件记录。
- 入口：普通暗室页的真实 WPF 控件流程。通过“＋节点库”选择“取样颜色编辑（旧版）”，确认工作流版本为 PV2。PV8 线性节点不宣称支持此入口。
- 隔离：`tools/PrivateWpfHost` 创建独立 window station / desktop 并在 job 中运行两个进程。`interactiveStation=false`、`inputInjected=false`、`switchedInputDesktop=false`。没有切换或操控当前用户桌面。
- 输入：独立脱敏合成 PNG，480×320。左半为 RGB(171,88,61)，右半为 RGB(38,84,165)。输入摘要只保留 SHA-256，不写入私人照片。

## 实际操作

1. 通过真实 `PhotoGradePageView` 的导入菜单载入合成照片，从 F2 原片新建可编辑变体。
2. 在专业模式节点库选择“取样颜色编辑（旧版）”，通过现有取样按钮和页面取样处理，以左半色块为取样目标。取样结果为 `(171,88,61)`，普通取样动作完成后 `IsSampling=false`。
3. 依次对同一颜色范围节点连续调整色相、饱和度、明度。每一项输入 5 个连续值，先通过真实滑杆绑定写入值，再触发真实拖动开始/结束事件以提交一个编辑事务。每一项都改变左半实际像素，右半未选中的蓝色块保持 `(38,84,165)`。
4. 使用产品“撤销”和“重做”恢复最后明度编辑。重做后等待 300 ms，最终图像哈希保持稳定，旧结果没有覆盖新结果。
5. 通过真实“保存项目”菜单写入项目，在第二个独立 WPF 进程使用“打开项目”菜单重开。重开后的 PV2、节点参数、完整 RGB 像素哈希与编辑进程一致。

## 结果

| 操作 | 左半中心像素 | 右半控制像素 | 输出哈希 |
| --- | --- | --- | --- |
| 取样前 | 171,88,61 | 38,84,165 | `E03B7A5533EB0DD6EB8295F547921D7F6DCDB1F47F2BC2270F691BDBD8E15395` |
| 色相最终 30 | 158,100,16 | 38,84,165 | `A9210505335312B821F09D7908EA92B124DB5645A045374A12044A4AF0461772` |
| 饱和度最终 -52 | 137,109,79 | 38,84,165 | `EBA00ED40A0795BCE29107488700C525B9F3BCF4F0BA1F6F4252AE789977AAF3` |
| 明度最终 36 | 252,221,188 | 38,84,165 | `77AE89725F9A730741B0AFAEA7A05AF63D74B7E8A5B76235F1644659E707063E` |

三项编辑在释放拖动时都只发布一次最终快照，随后最终帧与 Core `ColorStudioBitmapRenderer` 的同一栈渲染一致。编辑进程私有峰 183.41 MiB，重开进程 160.62 MiB，均低于 2 GiB 守卫，退出码均为 0。

## 重跑

```powershell
python docs/architecture/rc7-company/evidence/legacy-color-range/run.py `
  E:\Kitao-IsolatedRuns\guangjing-rc7-company-20261215\final `
  'D:\AI AGENT\.dotnet\dotnet.exe' `
  E:\Kitao-IsolatedRuns\guangjing-rc7-company-20261215\research\legacy-range-02
```

脚本会重新绑定产品包中的 `KitaoPhotoSelector.dll` 和 `RAWSelectionAssistant.Core.dll`，在非输入桌面执行编辑和独立重开。原始运行目录保留在本机，提交内容仅包含合成输入的摘要、参数和像素哈希。`Program.cs` 是普通 Release 测试窗口，不修改产品。

## 限制

该回归覆盖真实 WPF 控件事件、Core 处理、取样、连续参数修改、撤销/重做、保存重开和像素对照。它不宣称 PV8 线性节点支持旧版 ColorRange，也没有注入实体鼠标、DPI 或显示器光子测量。`publishedAtRelease=0` 对应色相和饱和度，说明按住期间没有额外发布快照。
