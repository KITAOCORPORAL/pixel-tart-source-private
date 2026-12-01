# 暗室：从项目索引进入后仍能按素材身份保存

从归片项目的「筛选编辑当前项目照片」打开一批照片后，可以再对同一原件使用素材库的「以素材身份进入调色」。补齐素材身份后，已有的原始、编辑和归档变体随同保存，工作文件重开时继续指向原照片。

旧普通 EXE `2.3.0+53a29c1447be6345a13e327ba07a2e9c3f4cd436` 已[复现](https://github.com/KITAOCORPORAL/pixel-tart-source-private/blob/1fe224ffb2b606d743094dc6ddf47f26f07c64cf/docs/validation/company-watch-selection-delivery-20261201/MIXED_ROUTE.md)：看守目录分别收进两张异内容同名 JPEG；先从项目索引打开，再从素材库打开这两张，保存只留下锁文件，未写出批次。`LoadTargetAsync` 只补目标的 `LibraryId/AssetId`，原始和非活动变体仍按路径识别，`ColorStudioSessionDocument.Normalize` 拒绝了混合身份。

修复先验证素材库解析结果、原有源哈希和版本目录，再为当前目标所有变体及删除撤销记录补齐身份。保留目标 ID、变体 ID、活动版本、原始/主变体、评分及编辑参数。旧共享目录保持独立；素材库已存在独立版本时提示分开打开，保留当前编辑。版本目录写入期间不能关联素材。工作文件的严格校验仍在，素材库入口根据真实载入结果导航。像素处理、ICC 和编码路径没有修改。

修复源码 `b88bb110d107a5535eae7aced9982710f912e1b1`。用 Windows x64 Release 运行 `DarkroomLibraryIdentityTests` 和 `ColorStudioFilmstripStateTests`，16 项通过、0 跳过。新增用例使用真实 SQLite 素材库：关联前尚未保存的曝光、非活动变体、原始变体、归档及撤销恢复均可保存重开；有独立素材版本则拒绝关联，原批次仍可正常保存重开，两个旧目录未改写。两项新增用例在未修复代码上均失败。

## 普通 EXE 复验

在新的独立数据根及非输入桌面运行普通 `2.3.0+b88bb110d107a5535eae7aced9982710f912e1b1`，使用红、蓝两张合成 `FRAME.jpg`。版本、EXE SHA-256 `9af09b03b8fd37dd5b5be672258e9da3861529165dbdc1601796cd67c8168f14` 和桌面 DLL SHA-256 `e955a48bfc4f48b522215cec28288479fcdce180945eb54bb7a2354895eedd7f` 均已核对。实际身份、快照摘要与进程读数见[脱敏回执](RECEIPT.json)。

| 独立进程 | 实际步骤 | Private Bytes / OS 峰值工作集 | 双 2 GiB 守卫 / 退出 |
| --- | --- | --- | --- |
| 12304 | 新建项目和素材库，两个看守目录分别收进 A、B，评分四星、两星，保存当前项目索引 | 885.00 / 903.11 MiB | 无 STOP / 0 |
| 40156 | 重开同一项目，用索引打开两图，保存初始工作文件；选择素材库中的两张独立卡片，以素材身份进入调色，再保存批次 | 488.42 / 475.16 MiB | 无 STOP / 0 |
| 47620 | 用原项目 ID 和已保存的批次正常重开，再保存与退出 | 408.68 / 381.36 MiB | 无 STOP / 0 |

对照三次保存文件：A、B 的内容 SHA 与各自看守原件相同，两张暗室目标 ID 和各自活动版本 ID 始终不变。绑定后二者是同一个库中的不同素材 ID，与实际可选的素材卡一一对应。A、B 各保留两个版本（各一个原始），每张在绑定前后只有变体的库与素材身份字段发生变化；绑定后的版本与重开后的完整版本逐项相等。本轮没有导出、测试手机或操作实体相机；完整客户选片和导出见[同项目闭环回执](https://github.com/KITAOCORPORAL/pixel-tart-source-private/tree/1fe224ffb2b606d743094dc6ddf47f26f07c64cf/docs/validation/company-watch-selection-delivery-20261201)。

对照比较的是目标及其编辑版本。重开后未激活的 B 再保存时，外层目标的共享目录修订字段由 `0` 变成空；本次普通 EXE 没有写共享编辑版本目录，因此不把整份原始工作文件或目录修订的保存行为视为等同验收。

家庭电脑先 `git fetch origin && git switch --track origin/fix/company-darkroom-library-identity-20261201`（已有本地分支则直接切换）。用两张不同内容的同名测试 JPEG 重走「项目索引 → 暗室 → 素材库以身份进入 → 保存批次 → 重开」；测试资料和运行原始证据均未入库。
