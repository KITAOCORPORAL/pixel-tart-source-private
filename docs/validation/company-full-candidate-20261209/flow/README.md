# 同一完整 Windows 窗口中的分割线、送选和交付

测试使用源码 `18ec6035dd7a7b004584d38f27a416aa79bcaaa1` 发布的默认完整 `KitaoPhotoSelector.exe`。已验收项目在 `E:\Kitao-IsolatedRuns\company-full-candidate-20261209\flow\run02\case\project.ptstudio.json`。运行目录中的 `first`、`second`、`approved-control`、`current-control` 分别保留首导、重开再导、亮版对照和摄影师暗主成片。最终工作文件保持客户确认 B 亮版、B 暗主变体、摄影师只手选 A。[结构化结果](RESULTS.json)

- 夹具用产品存储新建项目、素材库及 A、B 两张同名的 `FRAME.jpg`。A 是红底方形，B 是蓝底圆形。B 的待送选变体初始为 0 EV。摄影师用可见曝光滑杆将 B 调为 +1.25 EV 并从正常菜单保存。滑杆、送选时的持久配方和确认版本均核对一致。
- 同一普通窗口先导出亮 B 对照，然后在亮 B 当前照片页取得原片和调整后两个单图。分割线自中央向左端、从左端重新抓至右端、从右端重新抓回中央。13 个阶段分别读取 WPF 保留绘图的竖线、裁剪和六个 RGB 探针，各点显示与对应单图一致。按下至拖动时有捕获，松键后空移没有残拖，两轴平移为 0。该阶段通过私有桌面定向输入和只读观察 DLL 取得。第一轮未将私有窗口移入可操作区域，抓线失败，未作为产品结果。第二轮固定放置私有窗口并从普通键盘入口切出两个单图，完成全部检查。
- 沿用该进程发送 A 和 B，桌面独立无账户 Chrome 158 解码两张实际客户预览，按内容只勾 B 并确认。相册锁定于 v1/r5。曝光、分割、发布、同步、改主、首次客户导出在同一项目同一普通 EXE 进程中完成。两次真实进程均以 0 退出。
- 摄影师将 B 的 −1.50 EV 暗版设为主变体。此时只勾 B，从普通「导出主变体 → 导出所选」生成暗版成片。随后只手选 A，从「导出客户所选照片」执行首导，关掉整个进程后重新打开同一工程并再导。两次都只有 B 有确认标记，照片信息显示 B 原路径、客户送选亮版、+1.25 EV。
- 两次客户成片均只生成一张 B，与亮对照的全部 960 × 640 RGB 像素一致。两者距暗主成片的平均单通道绝对差均为 70.719818。四个独立导出任务逐项核对源摘要、资产、编辑版本与导出配方。暗主成片与此前相同源图同曝光的普通窗口暗主对照 RGB 摘要一致。首轮和重开时最高私有字节分别为 554,033,152 和 444,358,656，系统峰值工作集分别为 575,496,192 和 466,337,792；两个 2 GiB 守卫全程未触发。[以往普通窗口对照](../../company-confirmed-edit-20261208/DELIVERY_RESULTS.json)

## 复跑

需要 Windows x64、.NET 10 Windows Desktop SDK、Chrome 和装有 Pillow、Playwright 的 Python。`run.ps1` 的 `-OutputRoot` 必须为新的隔离目录。使用完整产品和配套选片服务的发布路径。正常窗口驱动、原图库身份核对和浏览器行为复用已提交的客户交付回放；分割线的定向输入和只读图层探针复用 TIFF 回放。首进程加载观察 DLL，第二进程按默认参数启动。键盘、指针、确认浏览器的操作由自动化执行；实体鼠标手感、显示器输出与手机 Safari 需在设备现场另验。

```powershell
./run.ps1 -Dotnet $sdk -ProductDir $publishedApp -ServiceExe $selectionService -OutputRoot $newRun
python -B ./verify.py $existingCase $redactedOutput
```

公司机的现有回放后端已随回放退出。`case/service-state` 保存自己的相册与预览。`case/private/service-profile.json` 指定 schemaVersion、独立端口及 instanceId；同目录 `service-owner.dpapi` 是本次随机 owner key 的 UTF-8 字节用 Windows CurrentUser DPAPI、空 entropy 加密的二进制文件。原始凭据、服务日志、客户私链及工程数据只保留在隔离目录中。
