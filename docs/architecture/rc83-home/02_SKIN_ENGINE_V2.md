# RC83 肤色引擎 V2

已在普通编码 sRGB 的完整画面上接入可选 V2。右键肤色取样按钮，选择“使用 V2 · 保留明暗细节”。旧配方沿用 V1。没有真人肖像与 Capture One 同片对照，CalibrationEligible=false。

## 明确的输入输出与版本

本批目标为旧编码sRGB float肤色节点中的独立V2明度均匀，不是PV8三线性肤色支持。输入已完成RAW解码/WB/矩阵/方向，显示参考sRGB D65，无alpha；进入公开OKLab D65，保留RGB32F，L变化后沿原22步色度压缩和sRGB编码输出。该编码域路径对负值/大于1仍受既有输出映射约束，不能用于PV8无界数据。V1与PV4/5/6历史结果不迁移；后续新选择须显式skin_version=2，缺字段即旧版。

## 两份固定成熟实现与完整独立执行

- SciPy1.18.1 commit `e4e854eaa8f18d807cd3496028e257e36caa93cc`，`scipy/ndimage/_filters.py::uniform_filter`：双精度可分离窗口均值，constant0配同样窗口ones归一化，形成截断窗口边界；BSD-3-Clause。现有固定安装和源码版本实际核对；没有向产品引入依赖。
- Math.NET Numerics5.0.0 commit `4435308e1b0efcb40dc483140059a4e3a2204044`，`src/Numerics/IntegralTransforms/Fourier.cs::Forward/Inverse`、FourierOptions.Matlab，二维零填充FFT卷积、相同ones归一化；MIT。官方NuGet SHA256 `44724254ce8ec6ab8917b9f931b7bfa0d6ee7016e481ee942dc6c07333a0995a`；DLL `83b41a608e438409d6520d01124f52f57409e229791c0e074e315ace7d9f4134`每次启动核对。

两份独立控制代码各自从相同RGB输入执行OKLab转换、完整引导局部回归、边界归一化、范围权重、平滑修正场和最终RGB色域映射，非仅卷积基元测试。[脚本](evidence/skin/compare.py)、[独立C#](evidence/skin/Program.cs)、[真实结果](evidence/skin/references.json)。它们验证本候选数学，不声称实际运行darktable/RT整套程序。

另外已读取固定darktable `20afd29eb3497dfbdf73eebbab369c0f91c132c3` 的 `src/common/guided_filter.c::guided_filter/_guided_filter_tiling`：RGB引导协方差3×3、sqrt_eps会平方、带重叠分块和奇异回退。RawTherapee `ed85e6628fdc7a7ef305cb8c32c7075f70111abf` 的 `rtengine/guidedfilter.cc::guidedFilter`：单通道回归、epsilon直接加入方差、默认可降采样及半径限制。两份文件头GPL3-or-later，仅研究不复制/翻译进产品；本候选采用独立数学与本产品已有颜色定义，不复用其源。预先猜测的darktable surfaceblur.c在该版本404已记录。GPL源码/下载和研究二进制留D本地，不进包。

## 候选公式及失败保留

半径按1600像素标准缩放。先截断边界boxmean，求base=mean(a)*L+mean(b)，其中a=(E[L²]-E[L]²)/(max(0,E[L²]-E[L]²)+.01)，b=E[L]-aE[L]。色度a/b各做两次较小窗口均值，形成低频颜色范围；以base替代逐像素L进行旧亮暗门限保护。delta=weight*(targetL-base)再做两次小窗口均值，最终Lout=L+amount*delta，保留原始高频残差。低频范围为0的像素原RGB直通，避免中性控制改变。H/C独立工具后续须保持旧语义；当前数值前置仅L0/30/50/70，不替代组合参数回归。

第一轮直接用逐像素范围与引导修正虽双参考一致，但真实阴影RMS在70约1.526、合成中间带0.893，未准入且完整失败结果保留D本地numeric01。第二轮平滑颜色范围与修正场后，合成五L带70的横向RMS约1.000；真实暗/中/高分区约1.010/.992/.977/.985/1.002。合成中L.4→约.57，低频改善未通过降低均匀量取巧。两个参考base/correction最大误差约3e−8，最终float最大误差见JSON；0逐float恒等，输入与授权原片哈希未改。

真实输入是授权Sony A550副本，SHA `5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd`，正式解码256×171代理；合成256×160保留原五L带/中性条。代理不代替全幅细节；猫/手/衣料不代替真人肤质。尚需边缘/噪声/混合范围、800及全幅、组合H/C、原生预览/保存重开/导出、资源与取消回归。故本研究只允许继续显式V2开发，不称画质最终完成，也不主张自动识别人/衣服。

## 重跑与边界

`dotnet build evidence/skin/SkinReference.csproj -c Release -p:ProductDir=<RC82第五包DLL根> -p:ReferenceDir=<校验过MathNet根> --artifacts-path <D独立根> -o <D研究bin>`，再运行 `dotnet SkinReference.dll <获授权A550> <全新输出>`，最后固定SciPy环境 `python -B compare.py <输出>`。项目只链接已验第五包Core用于原解码与MathNet独立参考；Python完整重做转换和最终输出。所有原片/像素留本地，仓库仅脱敏数值与研究控制代码。无新运行依赖，不打包第三方研究DLL。新增输出不可覆盖历史。
## 显式产品 V2 第一批接入与回归

CPU处理器已按skin_version=2分支接入，缺字段/1保留旧公式；未知版本明确拒绝。正式肤色取样按钮右键可选原版或V2，锁/只读/线性域拒绝，旧照片不自动迁移。H/C沿旧独立参数，只有L使用新空间低频修正。6个float平面按24字节/像素登记，取消传到全部行/列；输出保留来源空间、位深、方向及元数据。PV8仍明确不支持，不新增GPU/第三方运行依赖。

[实际产品800对照](evidence/skin/product.json)：固定A550 800×533及合成0/30/50/70最大绝对float差8.41e−7（阈值3e−6），零档严格相同；[双参考800](evidence/skin/references-800.json)记录完整过程。算法空间半径以1600像素标准缩放。初次研究驱动漏MetadataExtractor依赖而未运行成功，补正式依赖后另用新目录复验，未用失败数据替代。

[专项回归](evidence/skin/tests.json)：Core24/24、WPF7/7。未知版本拒绝、原版/零强度恒等、细纹RMS和有效均匀量、中性条、1像素边界、NaN/取消/资源持有；真实控件右键选择、锁保护、撤销重做、工作文件保存重开、PNG导出及原图字节保护。WPF私有非输入桌面guard561样本，exit0，私有峰228212736B、工作集296353792B。首Core23/24失败和首辅助启动未执行测试均保留，最终复测没有删断言。

仍未验证：普通最终EXE实体鼠标、真实人像、全幅RAW及TIFF16/ICC一致性、halo/噪声专项、PV8肤色。V2是可选首批能力，不能据800代理称商拍画质全部完成。

## 空间邻域边界审计补修

初次接入漏查专业RAW分区与旧RAW分条准入，确实可能把V2按窄条重算并改变半径/邻域；此风险由审计发现并已修复，不能把前批800全图数值通过当作分块正确。V2现在明确RequiresFullFrame。ApplyPointEffect和带不完整FilmTileCoordinates的管线拒绝V2；BoundedLegacyRawRenderer将其标记FullImage，旧RAW冻结/导出沿全图回退；SpatialLegacyRawRenderer对V2无论请求tile大小都只执行一次整幅处理并保持既有蒙版/强度合成。6平面额外预算与全图输出受资源准入约束，不用强制GC。

ProfessionalRawLocalEdits.Freeze在保存/重开/Region前拒绝包含V2的专业RAW配方，返回明确邻域未支持错误；正式右键V2入口在RawLocalEditing禁用，节点代理准入拒绝。旧版肤色依旧可用，不删除旧参数、不展平图、不静默降级。PV8及专业RAW局部/裁切/分条路径暂不支持V2；可用范围是普通编码sRGB完整帧，包括编码域二维图。HighPrecisionExportRows原本只接BasicTone/Preset，本次不扩展。RasterGeometry与RawLocal由其他任务处理，本批未动。

[专项边界证据](evidence/skin/spatial-boundaries.json)：Core31/31，含四项新边界/编码图序列化重开、任意tile设置相同全图像素、旧版point/band/专业准入、原空间节点与肤色回归。WPF7/7重新通过，普通编码工作文件保存重开及PNG导出保持。Release构建0错误；首次新增变量名与已有region冲突导致编译失败已更正并保留本机日志。未据此宣称新专业RAW空间全幅导出成功；该路径明确拒绝以保护原件/旧版本。

## 800 像素代理复核

[产品数据](evidence/skin/product.json)对应 A550 800×533 授权副本，包含手部、动物与衣料，缺少标准人像和同片 Capture One 输出。样本不代表肤质校准。低频明度向目标收敛时，纹理强度以局部相邻像素明度差的 RMS 比值表示，1 表示保持。

|明度均匀|中低带 L|中间带纹理比|最亮带纹理比|与 Math.NET 最大绝对差|
|---:|---:|---:|---:|---:|
|0|0.434557|1|1|0|
|30|0.483816|0.997116|0.960045|1.19×10⁻⁷|
|50|0.516655|0.995585|0.953184|6.12×10⁻⁷|
|70|0.549494|0.994369|0.951413|8.41×10⁻⁷|

70 档最亮带仍损失约 4.86% 纹理，不能套用较小代理数值或外推全尺寸面部。合成中间带 V1 在 70 档只保留约三成细纹的断言继续执行。肤色、相近色衣服误选、真实毛孔、噪声及轮廓光晕尚待专项复核。

## 明度均匀边界修正 V2.1

第二包在原 512×240 灰条用例 30 档失败，旧 V2 的低频色度会把边缘灰色带入选区。见[准入对照](evidence/skin/boundary/README.md)及[同一批产品像素复测](evidence/skin/boundary/product-development.json)。现右键肤色取样按钮选“使用 V2.1 · 保护中性灰和细纹”。老配方保持原结果，早期 V2 仍可明确选用。选区低频色相与原像素色度共同作用，单独保护中性色及范围外的高饱和通道。将每次扫描原本逐像素调用的参数查询提到循环外。

原版八组输出及 TIFF16 像素摘要与 RC8.2 一致。V2.1 在 0、30、50、70 四档完整 64 列灰带最大变化均为 0。合成中间带 70 档明度 0.4 → 0.56868，细纹比由 V1 的 0.30 变为 1.0014，暗带由 2.94 变为 1.0022。真实 A550 800×533 在相同 RC8.2 相邻差口径下，70 档暗带 1.0359、中间带 0.9964、最亮带 0.9582。与双参考最大绝对差 8.41×10⁻⁷。参考脚本要求相邻两点同区，RC8.2 产品探针按右边像素分区，边缘占比不同，两组 RMS 不混用。

开发专项 Core 16/16，WPF 4/4。覆盖贴边、同色衣料模拟、蒙版、图保存重开、原版及早期 V2、撤销重做、工作文件与 PNG。相似颜色仍需要蒙版隔离。不是语义选人。新增版本仅用于原编码域整图，完整线性 PV8、人像、C1 校准仍待验证。
