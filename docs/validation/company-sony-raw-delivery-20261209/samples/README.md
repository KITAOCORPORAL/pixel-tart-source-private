# Sony ARW 测试原片

两份原片均使用 `FRAME.ARW`。A 为索尼 A7 IV 的浓密绿叶与黑色院门，B 为 A7 III 的疏树、屋顶及小路。额外的小图对照是 A7S 拍摄的晴天城市山坡。三个原片都来自 raw.pixls.us 的逐文件 CC0 1.0 条目，实际下载后的 SHA-256 与站点目录逐项相符。已读取每份本地原片的 TIFF 相机标签、方向，并独立从 Bayer 数据去马赛克核对画面。三个方向标签均为 1，横向显示。[逐文件来源、许可和摘要](SOURCES.json) · [来源目录](https://raw.pixls.us/json/getrepository.php) · [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)

| 原片 | 机身 / 拍摄模式 | 传感器栅格 | 相机裁切尺寸 | 文件字节 |
| --- | --- | --- | --- | ---: |
| A | ILCE-7M4 / APS-C | 4736 × 3132 | 4608 × 3072 | 19,636,224 |
| B | ILCE-7M3 / 全画幅 | 6048 × 4024 | 6000 × 4000 | 25,639,680 |
| small-control | ILCE-7S / APS-C | 2816 × 1872 | 2768 × 1848 | 6,160,384 |

使用完整普通 Windows 发布 `18ec6035` 所附 `raw_r.dll` 0.21.1-Release 分别打开三份原件，逐个调用 `libraw_open_wfile`、`libraw_unpack`、`libraw_dcraw_process`，九个返回值均为 0。该项覆盖发布包所用原生库。桌面导入、RAW 路径和最终导出像素由各自的产品回放核验。`SOURCES.json` 的 `activeRaster` 来自 LibRaw 可见区域，`cameraCrop` 是机内裁切，两者可相差若干边缘像素。

公司机的样片根目录为 `E:\Kitao-IsolatedRuns\company-sony-raw-delivery-20261209\sources`。在其他机器复取时，从本目录运行下列 PowerShell 命令，将 `$destination` 指向新的测试目录。保留完整 RAW 和两层同名路径，可逐一与清单校验。

```powershell
$manifest = Get-Content ./SOURCES.json -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($sample in $manifest.samples) {
    $path = Join-Path $destination $sample.localFile
    if (Test-Path -LiteralPath $path) { throw "输出文件已存在：$path" }
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $path))
    Invoke-WebRequest -Uri $sample.sourceUrl -OutFile $path -ErrorAction Stop
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $sample.sha256) {
        throw "原片摘要与 CC0 目录不一致：$path"
    }
}
```

## 从两张 ARW 生成验收参考 PNG

普通光镜导入 `A/FRAME.ARW` 和 `B/FRAME.ARW`。独立参考 PNG 仅供验收程序辨认客户网页和成片中的画面。实测环境是 Windows x64、Python 3.13.13、rawpy 0.28.0（LibRaw 0.22.2）、NumPy 2.4.6、Pillow 12.2.0。用 rawpy 的 `half_size=True` 和 `use_camera_wb=True` 从传感器数据生成半尺寸 8 位 RGB，其余参数取该版默认值。随后 Pillow 使用 `thumbnail((300, 200))` 的默认双三次采样、`reducing_gap=2.0`，等比例缩入边框。两张原片方向都是 1。

在上面的 PowerShell 会话中继续运行。命令核对每张 ARW 的来源摘要，随后在 `$destination` 内生成两个参考 PNG。桌面回放会把它们放入案例的 `reference` 目录。

```powershell
@'
import hashlib
import json
import sys
from pathlib import Path

import rawpy
from PIL import Image

root = Path(sys.argv[1])
manifest = json.loads(Path("SOURCES.json").read_bytes())
for row in manifest["samples"]:
    label = row["role"]
    if label not in ("A", "B"):
        continue
    source = root / row["localFile"]
    with source.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != row["sha256"]:
            raise ValueError(f"RAW SHA-256 mismatch: {label}")
    with rawpy.imread(str(source)) as raw:
        rgb = raw.postprocess(half_size=True, use_camera_wb=True)
    if hashlib.sha256(rgb.tobytes()).hexdigest() != row["decodedRgbSha256"]:
        raise ValueError(f"Half-size RGB mismatch: {label}")
    image = Image.fromarray(rgb)
    image.thumbnail((300, 200))
    target = root / f"{label}-decoded.png"
    image.save(target, format="PNG")
    with Image.open(target) as decoded:
        print(label, decoded.size, hashlib.sha256(decoded.convert("RGB").tobytes()).hexdigest())
'@ | python -B - $destination
```

从 `full07/sources` 中的两份原件重新独立生成，与 `full07/reference` 中对应 PNG 的解码 RGB 和文件字节均一致。RGB 摘要覆盖从左到右、从上到下连续排列的全部 RGB8 通道。

| 参考 | 缩放前 | PNG 尺寸 | PNG 解码 RGB SHA-256 | PNG 文件 SHA-256 |
| --- | --- | --- | --- | --- |
| A | 2346 × 1566 | 300 × 200 | `8da1825108e1cb7faae2f8458f94598442199baef5a52a293a60b1e3913acfc4` | `27b0a610d2d1410c21cbb726d46cde9ad5cae33fc112dae186f661b74441db7b` |
| B | 3012 × 2012 | 299 × 200 | `251cadb72f4104756066049c7f11454c2df1a9609860d359e0331e3b2bf25824` | `c16d0cb4b82b2cee06c6aee91b37131387f2f3721d02adc0ff0dc1d88df5fe87` |

公司 `CompanyRAW` 中另有历史 A7 IV 原件 `DSC09916.ARW`，其 15 位三通道 Sony 编码此前被同一代产品解码器拒绝。追查保留在[已有诊断](../../r53-raw-local-closure-20261027/SONY_DIAGNOSIS.md)。本次三份开放样片保存在独立运行目录，仓库仅收录来源和校验记录。
