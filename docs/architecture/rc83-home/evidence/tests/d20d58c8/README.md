# RC83 首候选全量逐项对照

源码 `d20d58c8d16d68dcc73e5caed7ecd3c3a3a49517`，普通 Release 六工程完整无筛选；另列 SelectionApi 四项。只读已有结果，未执行测试或补跑。

|范围|总计|通过|失败|未运行|
|---|---:|---:|---:|---:|
|RC82 第五候选六工程|4253|4064|88|101|
|RC83 首候选六工程|4274|4105|67|102|
|RC83 服务（独立）|4|4|0|0|
|RC83 合计便利值|4278|4109|67|102|

旧失败26项转通过，5项旧通过转失败；原失败62项继续失败。新增20项通过、1项未运行，无旧行消失。重名数据行按多重集匹配，先配对相同结果，不用字典或集合去重。`candidate.tsv`保留4274行，`service.tsv`另保留4行，方便后续候选逐项比较。

新增失败：Core的10000项P3性能阈值、RAW取消后恢复；WPF的PhotographerTrialPage状态、R53节点缩图实例化（两项报文件占用）、Rc82限定器不可用状态。分类只描述首次错误，不据此宣称根因是环境或产品。完整原失败不被专项通过冲销。详情见`new-failures.tsv`及`failed.tsv`。

六个2GiB guard均未停止，Core/WPF退出1与真实失败一致；WPF私有峰1,899,175,936 bytes。服务guard退出0未停止。候选编译组件逐一核对SHA、六套TRX计数/完整状态/每工程run.json及WPF隔离环境均已核对。服务来源由同源run.json、无筛选TRX与guard绑定；六工程candidate清单未独立列出服务测试程序集，不能宣称其具有不存在的额外二进制绑定。

原始TRX、异常、机器用户、数据库、样本路径只留本机。表格只保留脱敏标识、相对证据路径、结果、分类和摘要。逻辑DPI91项通过不代表物理屏幕DPI验收。

首包已执行命令（仓库根）：

```powershell
$env:TEMP=$env:TMP=Join-Path $env:GUANGJING_HOME 'Temp'
$env:PYTHONDONTWRITEBYTECODE='1'
. (Join-Path $env:GUANGJING_HOME 'Tools/Enter-GuangJing.ps1') -Phase Build
$r="$gj\Artifacts\RC83-d20d58c8-regression01"
python.exe -B docs/architecture/rc83-home/evidence/tests/compare83.py `
 --root "$r/tests" --source d20d58c8d16d68dcc73e5caed7ecd3c3a3a49517 `
 --service "$r/service/run.trx" `
 --baseline "$priorDocs/evidence/tests/6b5c42c5" `
 --output docs/architecture/rc83-home/evidence/tests/d20d58c8
```

第二候选完成全量后执行同一命令，将`$r`与`--source`替换为该轮真实产物根和完整SHA，使用全新`--output`目录，并加：

```powershell
 --previous docs/architecture/rc83-home/evidence/tests/d20d58c8
```

脚本同时生成对RC82及首包的完整多重集对照、变化、原失败和新增失败。输出已存在时拒绝覆盖；不得混用候选组件或复用旧结果。下一轮输入不完整、隔离环境错误、摘要变化或guard/退出不符时拒绝生成成功结论。`status=FAIL`保留当前67项失败。
