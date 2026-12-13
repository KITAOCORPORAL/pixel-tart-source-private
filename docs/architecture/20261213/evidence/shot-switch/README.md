# RC3 联机切镜头后新照片仍冻结旧镜头：已复现

状态：**REPRODUCED / 产品行为 FAIL**。本次是独立的正式程序集/真实 ViewModel 命令测试，没有修改 `src`、`tests`、正式数据库或用户数据。未启动产品窗口、相机、浏览器或本体正常验收驱动。

来源为最终解压产品 `2.3.0+2f2d506b2a826087a6f5076669fa7aeb203a5108`。实际加载的产品及 Core DLL SHA-256 与 RC3 MEASUREMENT 相同，完整摘要见 [RESULT.json](RESULT.json)。工具创建全新隔离根、两条合成镜头 JSON，使用 STA Dispatcher；没有创建 `.db`。

1. 调用实际 `TetherCaptureViewModel.ApplyExecutionContextAsync`，初始镜头 A；界面当前镜头、落盘 `CurrentShotId`、父 VM `CaptureContext` 都是 A。
2. 执行实际 `vm.ShotExecution.NextShotCommand.ExecuteAsync(null)`，不是反射改状态。命令可执行，界面当前镜头与策划落盘已变 B。
3. 父 VM `CaptureContext.CurrentShotId` 仍为 A。
4. 按 `App.xaml.cs:303` 的同一发现条件分支，将 `CaptureContext` 交给实际 `TetherCaptureContextStore.FreezeAsync`。新合成 asset 的上下文 JSON 保存的镜头仍为 A。

结果中 `initial` 三项和 `afterNext` 五项均为 true，表示缺陷按预期到达；工具退出 0 仅代表复现断言成功，**不表示产品通过**。本次未执行真实到片、素材入库或导出，不能把这个 VM 证据写作真实摄影误交付已经发生。

## 原因与最小可行修正范围

`TetherShotExecutionViewModel.MoveAsync → SaveCurrentAsync` 保存新的策划 `CurrentShotId`；`TetherCaptureViewModel._executionContext` 只在 `ApplyExecutionContextAsync` 赋值。`EffectiveLookChanged` 回调仅更新仿色，未重建后续收片上下文。正式发现回调读父 VM 的 `CaptureContext`，因此落盘拍摄上下文继续使用旧快照。

下一轮建议增加明确的执行镜头切换完成合同：持久镜头与父 VM 的后续收片快照一起发布，更新 ProjectId/BookingId/ShotId/ExecutionRevision/参考等身份；已发现照片继续保留发现当时的冻结快照。切换失败或取消不得显示已切换后仍接收旧上下文。不要在异步解码完成后读取全局最新镜头来重新归属旧照片。

同时复核 `StartAsync` 再次 `ShotExecution.LoadAsync` 会选首镜头，以及直接进入联机只显示镜头而没有 `_executionContext` 的路径。最小回归应为 A 开始→收 A1→切 B→收 B1→切换中延迟/失败→重开核对两份冻结身份；本工具只证明其中切 B 后仍冻 A 的确定性缺口。

## 重跑

需要 Windows x64、.NET 10 SDK 和已解压 RC3 的 `GuangJing-x64` 目录，使用两个尚不存在的场次/工具目录；脚本核对固定 DLL 摘要再构建，所有生成物写入指定场次旁边：

```powershell
& docs/architecture/20261213/evidence/shot-switch/run.ps1 `
  -Product '<RC3解压根>/GuangJing-x64' `
  -Case '<全新的隔离场次绝对路径>'
```

原始工具首次构建漏写 `System.IO` 引用，未运行产品逻辑；补齐后构建 0 警告、0 错误，并在全新 `shot-switch01` 确定性复现。没有覆盖之前的任何场次。

## 同一工具验证下一版修复

原始 [RESULT.json](RESULT.json) 保持不改。扩展工具在新根 `shot-switch02` 重新运行 RC3，见 [REPRODUCED-extended.json](REPRODUCED-extended.json)：先冻结旧张 A，切 B 后冻结新张，再用当前上下文重放旧张，旧张字节和 A 身份均未变；新张仍错误归 A。结果保存合成项目、镜头和两张不同 asset GUID，便于核对，均非用户身份。

验证下一版时传入该版完整提交与解压目录，脚本根据该目录实际程序集构建；结果必须内嵌匹配提交、实际 DLL 摘要，同时满足“旧张仍 A、切换后新张 B、UI 和落盘为 B”。不使用 RC3 摘要约束下一版，但会记录实际字节摘要：

```powershell
& docs/architecture/20261213/evidence/shot-switch/run.ps1 `
  -Product '<下一版解压根>/GuangJing-x64' `
  -Case '<全新的修复验证场次绝对路径>' `
  -Commit '<下一版完整40位提交>' `
  -Expected fixed
```

`fixed` 模式满足合同才记 `FIX_VERIFIED` 并退出 0，否则记录 `EXPECTATION_FAILED` 并退出 1。新证据保存在新场次，不覆盖两个已保存的旧版复现结果。该验证仍是 VM/发现快照合同，不代替相机真实到片或最终交付。

## RC4 解压程序集复测

[RC4.json](RC4.json) 记录 `03f2d050` 的 `FIX_VERIFIED`。从甲切乙后 UI、策划和新照片冻结身份均为乙，旧照仍为甲。该工具只验证快照合同。相反方向的真实看守到片、档期、素材库与张数见[普通窗口回归](../shot-workbench/README.md)。
