# RC8 暗室导出与交付

## 工具箱压缩→ZIP→未发送邮件草稿

**已实现，限定本地草稿**。工具箱复用现有批量压缩 TaskEngine、WPF 编码器、源核验和无覆盖文件发布。正式压缩界面增加“清空批次”“ZIP / 邮件草稿”按钮。外部调用 `BatchCompressionViewModel.AcceptWorkflowSelection(Guid? projectId, IReadOnlyList<string> paths)` 接收同项目明确照片集合；忙时、已有其他项目、已有另一集合、无效或离线路径均拒绝，保留原批次。需要重新接收时显式清空。

压缩请求携带 ProjectId。每个完成任务从真实 `BatchCompressionItemResult` 的成功目标生成文件长度/SHA-256清单，按Windows当前用户DPAPI保护，存于隔离数据根 `BatchCompressionOutputs`。不遍历输出目录，不以通配符寻找成片，不打包同目录的外来照片。旧任务无新清单时不会显示可交付。

交付服务读取精确已核验结果，打开拒写/拒替换句柄并核对长度和完整摘要，创建新的随机交付目录。ZIP采用 `0001.jpg` 等包内名，不带原名、照片来源目录或本机路径。写完重新打开ZIP，逐条长度与解压SHA全部通过后发布。重复交付建立新批次，保留上次ZIP；篡改压缩结果或链接目标拒绝。源片与高清成片均不覆盖。

本地 `delivery.eml` 是 `X-Unsent: 1` 的MIME草稿，只有ZIP附件和待确认正文，无To、Cc、Bcc，不启动邮件客户端，不发网络邮件。用户需另行指定收件人与确认附件。按照base64膨胀、76列换行及头部开销计算20MiB预算；超限时保留已验证ZIP并提示保存路径，不生成超限草稿。该预算是本产品保守限制，未声称所有邮件服务都接受20MiB。

每次交付在输出目录留 `delivery.json`，在既有隔离数据根 `Data/DeliveryBatches` 保存同ProjectId、CompressionTaskId、批次ID、输出数、时间、ZIP摘要及草稿状态。路径只留本机，不进入ZIP或邮件正文。交付历史已持久化，尚未完整接入全软件项目历史界面与失败批次管理。

## 元数据和精度边界

压缩继续使用现有JPEG编码器，ICC保留选项单独生效；关闭“保留元数据”可移除EXIF/GPS，未新增细粒度EXIF字段策略。现有压缩界面仍只有JPEG输出、质量和最长边，无水印/格式转换新功能或完整交付预设管理。原暗室JPEG/TIFF/PNG、色彩空间与客户冻结版本保持原入口，不能以ZIP功能宣称这些全部参数在本轮新增或验收。

## 真实回归

[原TRX摘要与逐项](evidence/delivery/targeted.json)：Core压缩旧安全与新增附件预算 **10/10 PASS**。WPF **1/1 PASS** 是实际 `ApplicationCompositionRoot → BatchCompressionCoordinator → TaskEngine → WpfBatchCompressionEncoder → OutputStore → VM交付命令`，使用真实不同目录同名JPEG、已有外来输出。随后限定本轮交付与收片/分镜回归 **8/8 PASS**。最终联机/归属/压缩/交付合并Core专项 **49/49 PASS**。所有原测试日志与临时图像留本机，不作为最终全仓成绩。另保留上一轮49项中1项失败：测试在照片后写sidecar，被背景启动补扫抢先发现。修正为正式导出协议“标记先持久化再发布照片”，原断言不变，生产四处拦截逻辑没有调整。

实际核对：ZIP仅两条成功输出、每条完整解压hash相等、输出JPEG可解码320×240；邮件base64解回完整ZIP逐字节相同；无收件人、无本机根路径；源hash与外来文件hash不变；第二次交付新目录且第一ZIP保留；改写任一压缩结果后拒包；跨项目拒收，清空后允许新项目。Core另用16MiB文件证明MIME膨胀超过限制仅保留ZIP，未把该合成字节测试冒充JPEG图像验收。

最终普通Release原生窗口、同一PSYLOS1的20张确认成片、完整项目历史表和用户邮件客户端打开仍需全链验收。没有发送邮件或接触真实客户。

## 服务调用

```csharp
var task = await app.BatchCompressionCoordinator.StartAsync(
    new BatchCompressionRequest(paths, compressedFolder, new BatchCompressionOptions(
        PreserveMetadata: false, PreserveIccProfile: true), projectId));
await app.BatchCompressionCoordinator.WaitForCompletionAsync(task);
var state = await app.BatchCompressionCoordinator.GetTaskStateAsync(task);
if (state?.State != TaskLifecycleState.Completed) throw new InvalidDataException("压缩未完成");
var outputs = await app.BatchCompressionCoordinator.GetOutputsAsync(task)
    ?? throw new InvalidDataException("没有输出凭据");
var delivery = await new PhotographyDeliveryService().CreateAsync(outputs, deliveryFolder, "客户确认版交付");
```

调用在后台线程执行，照片集合按调用方原身份核对后传入。保留源文件和旧输出即可回滚，未改现有压缩恢复格式；新增DPAPI结果只对本机用户有效，换机器需重新压缩生成清单。
