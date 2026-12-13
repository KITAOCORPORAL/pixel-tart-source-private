# 同项目档期、策划、联机中间阶段

`run.ps1 -Case <已完成fresh的case> -Product <普通EXE>`，可由delivery/run.ps1的 `-MiddleScript` 自动调用。沿用fresh工作流项目ID与“索尼 RAW 普通入口实拍交付”项目名；不创建替代项目，不生成合成图，不改project.ptstudio.json。

正常窗口创建档期、策划两个镜头、关联档期、独立素材库；从镜头B开始看守，将sources/B/FRAME.ARW复制为watch/SHOT_B.ARW；实际切回前镜头A，再复制sources/A/FRAME.ARW为watch/SHOT_A.ARW。按原片摘要、Tether→Library桥接、BookingAssetLinks、冻结镜头上下文和策划概览逐一只读核对。源仅复制，不移动删除。

截图、UI清单、启动、退出、内存采样均middle前缀；不覆盖fresh/grade/reopen证据。通过后生成rc5-shots-done.json，失败生成rc5-shots-failed.json并保留现场；不强制关闭未知进程。

probe01演练使用普通 `4e9e00e6` 中间包，11个正常UI阶段全PASS，实际收到两张RAW，四条历史关联保留（2 Tether+2 Library），两个冻结镜头正确，两个档期素材绑定与源摘要正确，概览显示“已拍素材 2 张”，正常退出0。`PROBE01_VERIFIED.json`为脱敏核验。

演练后补充 `AnnotateCurrent`（RangeValue评分4+颜色绿）以及可选 `GJ_RC5_REVIEW_PANEL=1` 新面板步骤；这两项尚待新包普通实测，不能计入probe01通过。面板将刷新实际counts、把最近A从镜头A明确改B再改回A、逐次保存修订快照/截图，检查两个CaptureCorrections修订递增且原CapturedAssets不变；再次分配当前镜头应禁用或提示，不增加重复修订。新面板不能用旧包测试。

旧演练日志/内存回执最初沿用旧文件名；后续脚本已改middle前缀，完整旧case保留，未移走或改写历史。核验器仅对这一已知历史演练允许读旧文件名。
