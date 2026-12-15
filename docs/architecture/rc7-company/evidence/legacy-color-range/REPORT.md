# 旧版取样颜色编辑（ColorRange）实际 Release 回归

- 测试身份：冻结 RC7 普通 Windows x64 Release 包，源码绑定 `180a6c13060473bb6b33f9f81b41b64b9f79e306`。主程序和 Core SHA-256 由结果文件记录。
- 入口：普通暗室页的真实 WPF 控件流程。通过“＋节点库”选择“取样颜色编辑（旧版）”，确认工作流版本为 PV2。PV8 线性节点不宣称支持此入口。
- 隔离：`tools/PrivateWpfHost` 创建独立 window station / desktop 并在 job 中运行两个进程。`interactiveStation=false`、`inputInjected=false`、`switchedInputDesktop=false`。没有切换或操控当前用户桌面。
- 输入：独立脱敏合成 PNG，480×320。左半为 RGB(171,88,61)，右半为 RGB(38,84,165)。输入摘要只保留 SHA-256，不写入私人照片。

## 实际操作

1. 通过真实 `PhotoGradePageView` 的导入菜单载入合成照片，从 F2 原片新建可编辑变体。
2. 在专业模式节点库选择“取样颜色编辑（旧版）”，通过现有取样按钮和页面取样处理，以左半色块为取样目标。取样结果为 `(171,88,61)`，普通取样动作完成后 `IsSampling=false`。
3. 在同一个颜色范围节点上，分别向色相、饱和度和明度的滑杆写入 5 个值。测试先在 WPF Thumb 上投递 `DragStarted`，再通过滑杆 AutomationPeer 写入各值，最后投递 `DragCompleted` 并等待渲染稳定。三项调整都改变左半色块的中心像素，右半蓝色控制块的中心保持 `(38,84,165)`。
4. 使用产品“撤销”和“重做”验证单步历史。撤销使明度 `36 → 28`，重做使明度 `28 → 36`，完整 RGB 哈希与各阶段的记录一致。重做后再等待 300 ms，最终哈希保持稳定。
5. 通过真实“保存项目”菜单写入项目，在第二个独立 WPF 进程使用“打开项目”菜单重开。重开后的 PV2、节点参数、完整 RGB 像素哈希与编辑进程一致。

## 结果

| 操作 | 左半中心像素 | 右半控制像素 | 输出哈希 |
| --- | --- | --- | --- |
| 取样前 | 171,88,61 | 38,84,165 | `E03B7A5533EB0DD6EB8295F547921D7F6DCDB1F47F2BC2270F691BDBD8E15395` |
| 色相最终 30 | 158,100,16 | 38,84,165 | `A9210505335312B821F09D7908EA92B124DB5645A045374A12044A4AF0461772` |
| 饱和度最终 -52 | 137,109,79 | 38,84,165 | `EBA00ED40A0795BCE29107488700C525B9F3BCF4F0BA1F6F4252AE789977AAF3` |
| 明度最终 36 | 252,221,188 | 38,84,165 | `77AE89725F9A730741B0AFAEA7A05AF63D74B7E8A5B76235F1644659E707063E` |

三项编辑的最终预览均与 `ColorStudioBitmapRenderer` 调用 Core 处理同一节点栈所得的 RGB 字节一致。释放事件前的 `MatchedImage` 通知数分别为 `0 / 0 / 1`。测试特意等待明度第四个值的中间帧，以便核对撤销。释放事件后各收到一次最终图像通知，等待至稳定分别为 584.88、627.59 和 581.75 ms。编辑和重开进程私有峰分别为 183.41 和 160.58 MiB，工作集高水位分别为 226.27 和 202.20 MiB，两进程通过双 2 GiB 门槛并退出 0。

## 重跑

```powershell
python docs/architecture/rc7-company/evidence/legacy-color-range/run.py `
  $ReleaseRoot `
  $DotnetExe `
  $NewOutput
```

脚本会重新绑定产品包中的 `KitaoPhotoSelector.dll` 和 `RAWSelectionAssistant.Core.dll`，在非输入桌面执行编辑和独立重开。原始运行目录保留在本机，提交内容仅包含合成输入的摘要、参数和像素哈希。`Program.cs` 是普通 Release 测试窗口，不修改产品。

## 限制

回归范围为 PV2。取样由测试向页面的取样处理提交视口坐标。滑杆使用 WPF AutomationPeer 与定向的 Thumb 事件，实体鼠标手感、屏幕显示延迟和每种 DPI 的物理命中仍待现场验收。

## 最终包复测

以 9dd1d00a 的发布组件重跑同一 PV2 流程。最终目标色块为 (252,221,188)，蓝色控制块为 (38,84,165)，两次进程正常退出。完整 RGB 摘要仍为上表的 77AE8972…7063E。撤销、重做和独立重开通过。命令中三个变量分别表示带 package.json 的发行目录、SDK 的 dotnet.exe 和尚未创建的运行目录。[最终包结果](results-9dd1d00a.json)
