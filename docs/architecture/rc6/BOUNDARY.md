# RC6 客户确认版独立边界复验

日期2026-12-14。第二包正式源码 `da9c74eb6ed371115d75d21ec159b025efc4a034`，Core SHA `230952d0f65280a894efaeebd9dcee27ce54a34828cc45cb1411bd9e60159ca4`。读取第一包 `workflow01` 已完成的工作文件及业务工作区，使用第二包Core验证兼容；只对新隔离目录复制的RAW、TIFF、回执和新工作文件进行改名、替换、离线与普通变体条目删除。

没有操作原样片/用户Eagle库，不读取HTTP owner、邀请、登录或其他凭据。`workspace.json`仅在内存解析业务照片/确认/复制记录，未上传原业务文件。原始工作文件、业务工作区、A/B原片及确认对照在前后以完整SHA核对未变。未改产品和测试代码，无浏览器。

## 实际通过

1. 复制出来的正确RAW匹配；同路径用另一张RAW替换，自动匹配和人工定位均拒绝。
2. 隔离RAW改名后按内容认回。模拟离线时未找到，恢复后重新匹配。未冒充真实物理拔盘。
3. 在独立工作文件移除客户曾确认的**普通变体目录条目**，保留单独冻结客户快照和摄影师后来选中的主版；保存及重新读取后快照序列化完全一致，摄影师活动版本和手动选片不变。
4. 旧业务JSON缺RawCopies时默认空，历史不虚构已复制。当前有匹配凭据时保持已选1/RAW复制1。
5. 使用删除普通变体条目后保留的冻结快照，真实执行同一正式RAW→高精度稳定处理→完整TIFF16编码。4608×3072、16位、方向1、ICC **3144字节**与原客户确认对照逐行逐像素完全一致。两份完整文件SHA也完全相同：`bbebbea13a1657634d1faf7c85f4be32e7b2d0c8cf487e4c7b64962b2147f41d`；像素SHA `455ec26720e65122de51128f587887b0908d86b0dd497c8dce96f043c331fb89`。原ICC直接读取并原样传入，不用空ICC充数。
6. 同一源、摄影师后来修改的主版另行实际导出，像素摘要与确认亮版不同，客户快照仍保持。
7. 已解码的冻结master在原片副本离线后仍不能绕过来源核验导出，没有生成目标文件；恢复后再次导出与确认对照完全一致。同路径替换为其他RAW时拒绝导出，亦无错误成品。

第一轮复用旧RC5探针共11项通过；扩展完整编码和来源校验共16项通过。两次回执分开保留，不把前轮未导出写成已测。[首轮](evidence/boundary/core-first.json) · [完整再导出](evidence/boundary/reexport.json)

## 验证边界

这是实际解压包组件、真实授权RAW副本、实际保存重开和完整像素编码的独立验收。**没有通过普通窗口“删除变体”菜单完成删除**；删除是对隔离 `ColorStudioSessionDocument` 的普通版本列表作改动，再调用正式Store保存读取，随后调用正式稳定RAW导出API。没有调用完整 `ExportCustomerSelectionCommand` 的相册服务并发刷新检查。不能据此称作用户逐菜单连续工作流或真实客户手机验证。

没有伪造/覆盖原客户确认状态，不依赖普通变体目录重建冻结快照；隔离副本的输出清单无需发给任何客户。未覆盖任意复杂图、即时胶片、PV7或全部ICC组合；本次确认为既有稳定sRGB RAW版本、单曝光节点、锁定版本+1.25EV与后来主版分开。

## 复跑与回退

[BoundaryProbe.cs](evidence/boundary/BoundaryProbe.cs) 在RC5原探针基础上增加真实再导出、逐行完整TIFF比较及冻结源变化拒绝。[项目](evidence/boundary/BoundaryProbe.csproj) 用 `ProductDir` 指向第二包解压目录；`$workflow`为已完成且不再写入的隔离工作流，`$out`必须不存在。

```powershell
dotnet build docs/architecture/rc6/evidence/boundary/BoundaryProbe.csproj -c RC6Boundary "-p:ProductDir=$product" -o $driver
& "$driver/BoundaryProbe.exe" $workflow $out
```

探针拒绝已有输出目录；只变更自己新建目录内的文件。完整源与对照哈希不相等即失败。要回退此验收只需保留/归档隔离目录，不涉及产品数据格式迁移。原图、工作文件及确认结果没有修改。
