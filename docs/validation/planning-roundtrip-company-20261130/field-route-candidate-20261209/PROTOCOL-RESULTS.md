# 独立服务协议回归

2026 年 12 月 9 日，使用独立 Release 服务和合成项目运行 `tools/PlanningReview/accept_share_candidate.py`。九阶段全部通过，进程在测试结束后由脚本回收。下表从实际回执读取，只保留断言名、结果和经核实的范围；未附原回执中的端口、发布标识或任何入口和身份信息。

| 阶段断言 | 结果 | 本轮核对范围 |
| --- | --- | --- |
| `PARTIAL_AND_HASH_GATE` | PASS | 分段发布、缺失图片、错误内容摘要和未获授权调用 |
| `PARTIAL_RESTART_AND_RESTAGE` | PASS | 中断重开、重新暂存与过期发布确认 |
| `ALL_BYTES_WITH_INVALID_NATIVE_PLAN` | PASS | 原生策划无效时不生成可进入的已发布项目 |
| `LOST_ACK_AND_REOPEN` | PASS | 发布应答丢失和重开；项目造型分类从匹配的已保存原生来源恢复 |
| `MEMBER_INVITE_ARTIFACT_AND_PERMISSIONS` | PASS | 普通成员图片读取、负责人操作权限，以及双方读取相同的项目造型归属 |
| `DELIVERY_THROUGH_PUBLISHED_ROOM` | PASS | 客户、现场和内部稿的既有范围；同一修订、批注、图片和过期预览 |
| `CHOOSE_INLINE_TIMETABLE_SOURCES` | PASS | 按稳定行标识选择执行表、原文保留、独立附表、归档或失效引用、重复下载 |
| `READY_IMMUTABLE_AND_ISOLATED` | PASS | 已发布项目不被重新发布覆盖；同名项目和文档分离；已核实空造型集合 |
| `LEGACY_WORKBENCH_REGRESSION` | PASS | 历史单项目入口、权限与上传限制 |

本轮项目造型参考只取原生明确的 `Category == "造型"`：共享图片被列入，未共享造型计数保留，一般参考图不冒充造型。测试删除合成房间保存的该项新增元数据并重启，确认能从原项目与文档一致的隔离来源恢复。另一个原生项目没有造型记录时，结果为可核实的空集合。界面将无法核实的历史来源与已知空集合分别呈现。以上只读元数据未加入交付数据结构，客户和内部导出范围的现有回归均通过。

## 实际运行来源

测试基线提交为 `14f4950ffe6124da1cf779fc1e496de703d9fb6c`，包含本轮尚待提交的修改。以下 SHA-256 来自实际运行时的文件；它们用于识别本次执行，不能替代后续提交或正式部署的版本声明。

| 来源 | SHA-256 |
| --- | --- |
| 独立测试服务 `PlanningReview.dll` | `C6A2EE25B39DBC6FCCD5B17F497AE1B490378733527CB5D81050322E3AB4955C` |
| 原始协议结果文件，仅现场保留 | `6D82EF500F4F96973E6C888108C4C5AE737F5D6B8CCD5C271AD564F3F60310BB` |
| `tools/PlanningReview/accept_share_candidate.py` | `8E2796CBC46467609AF0ADBB9067E498624530014C64481A6D4C7D07454C54B3` |
| `tools/PlanningReview/NativePlan.cs` | `37EA3403060243A94A54D7EF864FA27B804D48A0AA0D2725C514F8158C8CB7A4` |
| `tools/PlanningReview/NativeWorkbenchProjection.cs` | `27CBBC396A79BDC91989BD81DE379D23CC18566E92119721F16D5267BCB4403D` |
| `tools/PlanningReview/Room.cs` | `B8489D61E68485E0F8C04761DA31626F6AA135143C8F451E60210A3C93F3B61F` |
| `tools/PlanningReview/Workbench.cs` | `707E63F8DE040248697C382DB8A4C70D4D0EAB497F1393F58B6B71B467E55ED1` |

动态关联、镜序变化、非当前镜头的讨论不混入、备注与上传控件引用保留，以及造型归属的未知、已知空、缺图三种情况，另由 `test_field_details.cjs` 的模拟 DOM 检查通过。`test_field_timeline.mjs` 和既有中文输入法守卫测试也通过。浏览器实操与实体设备范围以本轮浏览器验收记录为准；协议和模拟 DOM 检查不代填实体笔记本结果。
