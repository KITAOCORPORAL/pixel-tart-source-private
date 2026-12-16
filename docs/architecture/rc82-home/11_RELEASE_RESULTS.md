# Windows x64 候选交付

状态：UNVERIFIED。RC8.2 发布脚本已准备，未绑定最终产品源码、未构建候选包、未创建新快捷方式。待集成负责人冻结产品提交后执行本节流程；不以脚本编译通过表示软件交付完成。

计划独立根：本机隔离 RC8.2 artifacts 下 `release01`。沿用旧格式：`stage/GuangJing-x64`、`stage/service`、`unpacked/GuangJing-x64`、`package.json`、`verified.json`。ZIP 名为 `GuangJing-RC82-<commit前8位>-win-x64.zip`。同时包含 WPF 桌面及独立 SelectionApi 服务的自包含 .NET 运行时。

独立桌面入口必须为“光镜 RC8.2 家庭工作流版”，数据根 `GuangJingRC82HomeWorkbench`。既有 RC8 及所有旧快捷方式与工作区保持。入口创建前拒绝已存在的新版本入口，不覆盖其他开发成果。默认空工作台，不导入客户数据库或私图，不自动启动服务器。

准备验证 PASS：PowerShell 发布与入口脚本解析、Python 打包及逐文件验包脚本解析、原生 EntrySmoke8 工具 Release 编译。准备报告明确 `productPublished=false`、`sourceBound=false`。全部构建输出位于隔离输出盘，不写 C 盘工作树。

正式流程：冻结源码→Release publish 两程序→检查版本和源码身份→拒绝测试数据库/原片/凭证等入包→ZIP→逐文件解压比较→独立二次核验→创建独立快捷方式→在新建非输入桌面从实际快捷方式启动→确认工作台可见→正常关闭→原生截图核验→SQLite完整性/空工作区核验→核对旧快捷方式摘要。若原生 PrintWindow返回空画面，须保留失败并另行只读安全截图，不能将空白当成视觉验收。

可重复脚本均位于 [evidence/release](evidence/release/)。发布入口 `publish.ps1 -Root <全新目录> -SourceCommit <完整40位提交>`。回退使用旧版本既有入口及对应旧工作区；保留 RC8.2 数据副本，不让旧客户端回写唯一新版数据。
