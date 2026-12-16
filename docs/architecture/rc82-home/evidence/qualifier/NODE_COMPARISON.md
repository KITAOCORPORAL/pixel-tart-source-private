# PV8组合限定器 V1 数值准入

**VERIFIED_RESEARCH + 产品Core回归PASS**。明确新参数`keyVersion=1`后才启用柔和三轴选择；无该参数的旧PV8图沿用原色相Ramp与线性Y乘积，未暗迁。新参数仍序列化于既有NumericParameters、没有新数据库或外部产品依赖。

输入为节点前的声明工作域RGB32F（sRGB D65/ProPhoto D50/AP1 D60），RGB保留负值和超白，无alpha，RAW黑位/相机WB/输入配置已完成。H取工作RGB最短圆弧角（可跨0），S=max>0时clip((max-min)/max,0,1)，非正max取0；近中性色相权重在S .01至.05间平滑淡入。线性Y取该工作域XYZ第二行。三轴权重相乘、可反选整体，之后与空间笔刷相交；不反选空间笔刷、不重复相机WB或ICC。输出仅[0,1]权重，在节点强度前应用，RGB不裁切。不是Lab感知色相、相机绝对测色或肤色识别，CalibrationEligible=false。

羽化使用零端斜率三次Hermite：smoothstep(t)=t²(3−2t)，t从外界距离/羽化宽度推导。宽度0为硬边，选择区内1，越界渐为0；反选为1−组合权重。新S上下界0..1，亮度上下界0..4；上下界倒置拒绝。NaN/Inf拒绝。

两个独立固定成熟实现实际执行：

- Colour0.4.6 `0c6f868c4b5c5ae861f868ba8015be3abf0f92f0`，`colour/models/rgb/cylindrical.py::RGB_to_HSV`，BSD-3-Clause。本机源文件SHA记录于[回执](reference.json)，当前网络Contents对该旧固定源403，保留失败，不冒称新下载成功。RC7已有该版本及许可固定证据，研究依赖只留本机。
- SciPy1.18.1 `e4e854eaa8f18d807cd3496028e257e36caa93cc`，`scipy/interpolate/_interpolate.py::BPoly.from_derivatives`与`_cubic.py`，BSD-3-Clause。通过BPoly端点值0/1、端点一阶导0/0独立构造羽化，没有使用产品smoothstep代码。当前固定元数据/源和许可证已由主线Contents API下载到本机refs，执行源摘要在回执。没有复制实现或新增发行依赖，若再分发其研究包需保留许可/版权。

另查darktable固定`20afd29e` blend及Colour源网络抓取被403，Natron请求也失败；它们不作为已运行对照或准入依据。OpenCV可选研究依赖下载超时已停止，未装全局；不是本次验证必需项。

实际授权A550副本SHA-256 `5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd`，经原正式解码至线性D50，抽样90,172 RGB（含负灰/超白/中性/两侧过零红色），两轴启用和反选两轮，产品float对独立Colour double HSV+SciPy Hermite组合。最大权重绝对误差2.4673×10⁻⁶、均值6.68×10⁻⁸以下、无NaN。参数与最差样本位置全保留于[数值](reference.json)。样本像素仅本机；不进Git。执行入口[独立脚本](reference.py)与[正式Core抽样器](Program.cs)。

Core专项21/21通过，含旧PV8图历史期望不变、新版过零/羽化/反选/NaN/空笔刷、实际effect与matte同权重、序列化一致及新限定器整图CPU保底。[清单](core-tests.json)。新V1暂拒GPU，不忽略限定器继续shader。纯产品Release0错误4既有警告；真实UI另单独验收，不将Core通过替代窗口操作。
