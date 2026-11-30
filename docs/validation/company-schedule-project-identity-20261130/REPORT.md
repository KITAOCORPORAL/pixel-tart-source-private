# 手机改期后，从已有桌面预约进入对应项目

产品基点 `f84f8b2d9f68d668c6387089832e6f52cdd24dab`。11/22 真 iPhone 与普通 PC 的家庭预约双向回执见 `git show d4965956:docs/validation/home-acceptance-20261122/native-final/PHONE_BIDIRECTIONAL_FINAL.json`：同一预约 v2 → v3，桌面读到手机改期；桌面改到 v4，用户确认手机显示 v4。该回执没有从该预约打开策划的验证。

**11/30 红绿验证（后台，非真机或窗口点击）：** Release .NET SDK 10.0.302，Windows x64；每次使用新合成数据库、仅监听 loopback 的真实 Schedule Server、WPF 桌面 ViewModel 和独立输出目录。两个项目同名，均预存策划文档，仅目标项目关联测试预约。桌面在“全部未归档排期”打开预约后，模拟手机通过受保护的正式 PUT 把开始、结束各延后 15 分钟。

| 观测 | 基点 | 修复版 |
| --- | --- | --- |
| PUT 回执；刷新后列表时间 | v2；正确 | v2；正确 |
| 已打开详情的预约 ID、项目 ID、版本与起止时间 | 详情未跟随刷新，断言失败 | 全部匹配 |
| 从详情执行“完整拍摄策划” | 在前一断点停止 | 载入预存项目和文档 ID；反查预约 ID 一致；同名另一个项目版本和文档均未变 |

根因：`WorkCalendarViewModel.RefreshAsync` 的全局搜索分支更新列表后提前返回，绕过原有的详情读库。修复复用原有的详情刷新判断，不更改服务、数据结构或策划编辑器。验证使用产品日历详情命令、实际 `PlanningRequested` 参数和策划 `OpenProjectSafelyAsync`；回归工具自行连接这两端，未启动普通桌面窗口。服务与桌面程序集运行版本均为 2.3.0.0。修复版实测 `KitaoPhotoSelector.dll` SHA-256 `4a4e86db2c31359cccb763a5f754a40a025ba8a8815a11d1bb85bb2180d7b230`；`Guangjing.Schedule.Server.dll` SHA-256 `57525a1ca1690cde1a36ca087c2c278953997ec7ff47687a513aada722f6c4ca`。

重跑：Release 构建 `tools/MobileScheduleAcceptance` 和 `src/Guangjing.Schedule.Server` 到独立输出。用 `MobileScheduleAcceptance.exe seed <新根>` 建立合成数据库；仅为此根启动服务，传入 `--Schedule:Root=<新根>`、`--Schedule:OwnerKeyFile=<新根>/schedule-owner.key`、空闲 `--Schedule:Port=<端口>` 和 `--Schedule:PublicBaseUrl=http://127.0.0.1:<端口>`。执行 `MobileScheduleAcceptance.exe project-identity <新根> http://127.0.0.1:<端口>`。本轮 seed 5 条，project-identity 14 条（含 HTTP 状态），通过。结束自己启动的服务；邀请、令牌和运行库均不入 Git。

实机下一步：以同一修复版启动普通 EXE 和服务，选择一条已关联策划的测试预约，记录其预约、项目和策划文档身份；桌面打开全局搜索中的预约详情，iPhone 保存一次改期，桌面按刷新并从此详情点“完整拍摄策划”，核对同一版本的时间、项目和文档身份。这一整段尚未做真机复验。
