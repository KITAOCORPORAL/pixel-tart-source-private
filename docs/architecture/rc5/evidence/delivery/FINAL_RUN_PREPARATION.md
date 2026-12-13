# 正式候选复跑准备

状态：准备完成，等待正式包目录及实际源码提交号；本记录不是正式候选验收通过证明。

## 浏览器边界核查

已读取 delivery/run.ps1 → run.py →普通产品Driver及middle/run.ps1的完整启动链、引用的WindowDriver/desktop.py/workbench基础驱动，以及客户customer_http.py。

- 进程启动仅涉及dotnet构建、Python、显式普通产品EXE、本地测试服务、私有非输入桌面驱动，以及显式传入的MiddleScript。产品启动UseShellExecute=false；无URL进程参数。
- 客户操作由customer_http.py的urllib直连127.0.0.1随机端口，禁用系统代理和跨来源重定向，Pillow解码JPEG；不运行浏览器、网页脚本或WebView。browser.json仅是历史文件名，验证要求browser=null和transport=public-http。
- 未调用Chrome、Playwright、Selenium、CDP、Computer Use、webbrowser、os.startfile、Start-Process URL或--open。送选链接只读写本次case/private文件，不打开链接。
- 恢复模式导入open_candidate.owner_key，仅调用本机DPAPI解密函数；该文件的主入口受__main__保护，导入不会执行候选启动流程。
- 此结论适用于当前仓库MiddleScript；正式复跑使用本次已核查的显式脚本，不传其他外部脚本。

## 入仓资料核查

范围为rc5/evidence/delivery、middle、raw：8份JSON均成功解析，字符串扫描未发现个人绝对目录、UNC地址或凭据值。剩余ID、摘要、版本和测试结果为隔离项目核验证据。脚本的服务、原片、Python、case及候选包均显式参数化或环境变量注入，无个人目录默认值；微软文档链接为公开资料。

凭据只在运行时生成，DPAPI/邀请/完整工作区和服务状态只落本机case，不在此次入仓清单。代码里的token、owner_key、dpapi等为处理逻辑/字段名，不是实际凭据。

三张既有截图含本机隔离测试目录，已复制至本机artifacts下local-only-screenshots，逐文件SHA核对后从当前Git树移出，相关文档同步改为本机留存。历史提交仍有原截图；本轮不改写历史、不强推。后续正式截图只留本机，提交脱敏文字回执。

## 正式运行方案

使用全新相对case：`artifacts/gj-rc5/final/workflow01`，其同级tools和middle-tools不得预先存在。此名称以正式开跑时实际无冲突为准；保留所有旧probe目录。

在仓库根执行（路径由本机环境提供，不写入仓库）：

```powershell
$env:GJ_RC5_REVIEW_PANEL = '1'
& docs/architecture/rc5/evidence/delivery/run.ps1 `
  -Case ([IO.Path]::GetFullPath('artifacts/gj-rc5/final/workflow01')) `
  -ProductDir $env:GJ_QA_PRODUCT `
  -ServiceDir $env:GJ_QA_SERVICE `
  -Python $env:GJ_QA_PYTHON `
  -PhotoA $env:GJ_QA_PHOTO_A `
  -PhotoB $env:GJ_QA_PHOTO_B `
  -MiddleScript ([IO.Path]::GetFullPath('docs/architecture/rc5/evidence/middle/run.ps1'))
```

开跑前核对正式2.3.0+SHA、EXE/Core等映像摘要、两原片不同摘要和明确路径；不以中间包2.3.0结果替代。fresh→middle→grade→reopen预计约8至10分钟。中段30分钟上限及失败保留机制不变。

判定要求：同一fresh项目、档期和两镜头/两RAW/素材桥接；星级4及绿落库；面板counts正确；A→B→A两修订且原历史不变；客户HTTP确认B；原归档B=Matched/A=NotSelected；RAW定位/隔离复制/重启重验；摄影师主版、手选A、客户确认亮B独立；六个RGB16输出全像素、四个普通进程退出0和2GiB守卫；目视查看实际输出。真实Chrome显示与手机仍单列未验。

失败时保留case及原始证据，区分产品/驱动/环境失败；不改产品或tests制造通过。只在fresh/middle后grade前支持ResumeAfterMiddle，后半失败另建全新case复跑。
