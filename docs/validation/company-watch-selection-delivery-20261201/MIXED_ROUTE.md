# 单独复现：项目索引目标再附加素材库身份后无法保存

在 `2.3.0+53a29c1447be6345a13e327ba07a2e9c3f4cd436`，新项目中的两个异内容同名 JPEG 已经由两次看守会话分别入库。本次只复现了双目标。独立进程重开该项目，重扫得到两条 JPEG；回到「来源与索引」→「筛选编辑当前项目照片」，两个基于路径的编辑目标被载入。再去素材库选中上述两条素材，使用「以素材身份进入调色」，返回暗室后「保存批次」到一个新的工作文件。驱动核对了原生保存对话框中填写的绝对目标；出现会话锁，但没有写出工作文件。产品日志：

```text
System.IO.InvalidDataException: 编辑版本身份无效。
   at RAWSelectionAssistant.Core.Services.Projects.ColorStudioSessionDocument.Normalize()
   at RAWSelectionAssistant.Core.Services.Projects.ColorStudioSessionStore.SaveAsync(...)
   at RAWSelectionAssistant.Core.Services.Projects.ColorStudioSessionStore.SaveCheckedAsync(...)
```

进程 PID 42592，Private Bytes 471.99 MiB，OS 峰值工作集 444.52 MiB，未触发容量守卫；驱动在等待工作文件超时后结束诊断，该进程没有正常结案。普通 EXE 和主验收同版，项目、工作文件及相册不同。`LoadTargetAsync` 对同路径目标补入 `AssetId/LibraryId`，而 `Normalize()` 要求目标上所有编辑版本的素材/库身份一致；日志没有逐个列出不匹配版本。单目标未做现场验收。修复及其验证应使用独立分支。

先前另一次普通进程观察到，看守完成回到已打开的库页时卡片数还是 0，但 SQLite 已有两个素材；新进程重开同一库后两个真实卡片和四星/两星都可见。没有在这个停点执行显式刷新，没有把它判为刷新故障。另一次仅从素材库进入暗室，两张图可见但「发送客户选片」未启用；此入口没有先绑定归片项目。
