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

## 12 月 1 日：同版本普通桌面和 PC 移动视口

**普通 EXE 业务接续通过；真实 iPhone 未运行。** 产品源 `ef1d2753e88f0ef1cf43f65737dafa3868fada04`，复用前述 Release 桌面及正式 Schedule Server。普通 `KitaoPhotoSelector.exe` SHA-256 `8ecabf7174d2030b39579c248d87d3aff7bb109c6077968b3fb51191d3f48366`，桌面及服务 DLL 与上节一致。这次由独立 Windows 桌面上的普通窗口实际执行，不是 ViewModel 测试。未更改产品源码或策划编辑器。

- 运行 `MobileScheduleAcceptance.exe project-phone-seed <全新空目录>`，通过原仓储建立两个同名项目，每个项目各有一份不同 ID 及正文的策划，仅 B 关联唯一预约。演练和待手机操作各用一套，数据库、文档及服务独立。
- 普通 EXE 以 `--mobile-schedule --booking-id=<合成预约>` 打开 B，UIA 在“更多日历筛选”中选择“全部未归档排期”。详情保持打开，在演练开始前显示 12 月 2 日 `14:00–15:00`，全局列表仅一项。
- 独立 PC Chromium 158，390×844 移动视口，通过本次隔离 HTTPS 访问真实 `/calendar`，仅该浏览器进程允许测试叶公钥。网页读 v1；填开始/结束各延后 15 分钟，点击“保存修改”，页面显示 v2，重新读取仍为 `14:15–15:15`。未通过脚本直接 PUT 代替网页提交。
- 原普通 EXE 实际点击刷新，仍打开的详情显示 `2026-12-02 14:15 — 2026-12-02 15:15`；在原详情点“完整拍摄策划”，窗口呈现目标《预约关联文档 B》、正文“合成测试 B”，未显示 A。核对 B 项目和文档 ID 与事前保存相同，关联原预约；同名 A 的文档 ID 未变且仍未关联；两份策划版本均为 1。
- 人用副本另建预约，桌面停在“全部未归档排期”中已打开的 B 详情，v1 `14:00–15:00`。从公司 PC 访问仅绑定以太网接口的 HTTPS 入口：页面/JS/CSS 200、带受权身份 B 详情 200、匿名详情 401、对外设备管理路径 404。Windows 未改信任，iPhone 不可由此推定为已信任或可达。原服务仍仅监听 loopback，专用转发仅开放本次测试的网页、阅读和改期路径。
- 连接限制：正式服务拒绝明文非 loopback 公共入口，网页保存依赖安全上下文 `crypto.randomUUID`。原 Tailscale 未登录且无 Serve 配置，未发现可供本轮独立使用、iPhone 已信任的证书。完整邀请和证书材料留在本机；不跳过手机证书警告，不改系统或手机信任。

真手机下一步：公司 Wi-Fi 下，Safari 打开本机保存的有效测试邀请；若提示证书不受信，在此停止，换已授权且手机信任的 HTTPS 入口。若验证成功，确认 B 为 v1，仅改 `14:00–15:00` → `14:15–15:15` 并保存，等显示 v2；随后在已开详情刷新、打开策划，核对原项目及文档身份。预约时间为公司预约当地时区。
