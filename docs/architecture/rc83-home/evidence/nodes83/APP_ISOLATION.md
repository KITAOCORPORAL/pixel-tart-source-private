# 完整 WPF App 测试进程及前置条件修复

原 `Run` / `RunHost` 在一个testhost中多次 `new App()`，WPF Application仅允许一个进程实例；重开测试另有“必须不同ProcessId”断言。仅调整普通测试应用复用不能满足该验收合同。

18个入口现在经原 `Rc82RawProcessFixture` 启动独立精确方法testhost：company5、favorite3、usage3、http6、hosted1。原测试体、UIA/系统对话框、像素、存储和不同ProcessId断言保留。`Rc83AppProcessFixture` 沿用 `run-release82.ps1` 场景顺序，明确执行所需前序方法；每组在本次父进程生成的新根中共享runtime及LOCALAPPDATA，输出独立。仅成功TRX可记为本次前序成功，不读取旧run的成功；失败保留并阻止同组无意义重试。没有伪造DB/回执或Mock服务。

公司Busy只依赖创建，第三次重开依赖创建及第二次重开；LinkedBooking独立。favorite及usage为各自链，HTTP保留原离线/上线/错误回执/最终确认的真实运行条件，不声称fixture提供外部服务。

本机 `D:\guangjing\Reports\Nodes83`，详见 [app-isolation.json](app-isolation.json)：

- build08 WPF Release测试工程0错误408警告，7.37秒，非最终整包警告数。
- app01外层2/2 PASS，实际3个子进程原方法均PASS。直接请求favorite第二阶段先在另一个进程完成第一阶段；hosted完整App也通过。守卫未触发，私有峰值810614784字节。
- app02外层4/5 PASS，实际8/9子方法PASS。公司创建/第二次/第三次/Busy、usage两阶段、favorite前两阶段均通过；缓存避免同组再次创建。2GiB守卫未触发，私有峰值828448768字节。
- app02 favorite第三阶段 **FAIL保留**：已经进入真实系统Save对话框，`NativeExport` 的UIA操作抛出 `UiaCoreApi.CheckError / InvalidOperationException`。不是重复App故障，也不当作功能完成；未改断言或循环重跑使其通过。
- 全18项及真实HTTP多阶段本次尚未执行，最终全量交主代理执行。历史根不被修改，原照片/截图/数据库/链接不上传。
