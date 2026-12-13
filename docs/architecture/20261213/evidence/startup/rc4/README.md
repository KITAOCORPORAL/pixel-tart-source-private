# RC4 三组交替启动与正常退出

**PASS：旧基线53bdddd1、RC4各3次，六次工作台可见并正常exit0。** 日期2026-12-13。新场次 `startup-rc4-paired-01`，不改RC3记录或任何RAW数据。

源码 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`，正式解压RC4的EXE及3个程序集按 [rc4-package.json](../../rc4-package.json) 重算核对，实际版本包含完整源码SHA。基线仍为前轮同一普通自包含53bdddd1包。两者使用同一原生驱动/只读截图hook、新独立非输入桌面、新空运行根、2 GiB allocation上限；不切换用户桌面，不跑浏览器、不强杀。

按要求在准备后等待约2分钟才开始。**同机全量测试及RAW交付重验同期进行，未控制负载或清OS页缓存**；该条件写入 [RC4.json](RC4.json)，不能将差异归因某项产品修改。

| 配对 | 旧基线 ms | RC4 ms | RC4减旧基线 ms |
| --- | ---: | ---: | ---: |
| 1 | 3472.58 | 3046.46 | -426.13 |
| 2 | 2773.79 | 3246.34 | +472.55 |
| 3 | 4184.19 | 2857.01 | -1327.18 |
| 中位数 | **3472.58** | **3046.46** | **配对差中位数 -426.13** |

主指标仍是OS进程StartTime到外部UIAutomation观察到可见/启用 WorkbenchRoot与关闭按钮，120ms轮询；不是精确首渲染栅栏。截图在ready标记后另请求，等待单列；普通关闭亦单列。RC4启动范围2857.01～3246.34ms，旧包2773.79～4184.19ms。第二对RC4更慢，**仅能说明本轮三对没有稳定重现明显启动退化，不能宣称启动稳定提速或归因优化**。

RC4三次正常关闭2524.05/2535.86/2566.43ms；旧包2910.30/2545.06/2653.84ms。六次均exit0、无强杀、2 GiB守卫未预警；旧包私有峰270.98～273.37MiB，RC4为271.48～278.27MiB。六个独立主库关闭后均 integrity=ok、foreign-key0、Projects0。实际查看第一轮RC4 [工作台截图](rc4-workbench.png)，正常工作台、日历和空任务/项目可见；其余五次不额外宣称逐张人工目视。

## 复跑

旧RC3默认参数保持不变；RC4须显式传候选提交和真实包清单，必须新根：

```powershell
& docs/architecture/20261213/evidence/startup/run.ps1 `
  -Root '<新的配对根绝对路径>' `
  -Baseline '<53bdddd1普通自包含目录>' `
  -Candidate '<RC4解压根>/GuangJing-x64' `
  -CandidateCommit '03f2d0506722301cf874a66e9f8d8b9a79ddfc8b' `
  -CandidateManifest 'docs/architecture/20261213/evidence/rc4-package.json' `
  -LoadNote '<实际同期负载说明>'
```

新candidate必须有manifest sourceCommit匹配，四文件摘要匹配、实际EXE内嵌完整源码SHA匹配才计入；不会用最新源码名替换旧二进制证据。若超时保留新进程与场次，工具不强杀。脱敏RC4.json无本机绝对路径、认证或用户资料。
