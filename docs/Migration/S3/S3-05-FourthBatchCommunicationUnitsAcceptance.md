# S3-05 第四批通讯单元迁移验收报告

> 验收日期：2026-12-05（Asia/Shanghai）  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 新项目：`E:\代码\CSharpProjects\121MES.Next`  
> 范围：`ComUnit_CodeReplace`、`ComUnit_UnloadReport`、`ComUnit_CompRemoval`

## 1. 结论

三个旧通讯类已完整阅读并完成 DevicePlugin 边界内的迁移。CodeReplace 的真实地址、
读取顺序、数组转换和回写码已通过旧配置快照与模拟 PLC 对拍；UnloadReport 和
CompRemoval 完成代码能力迁移，但真实旧配置中实例数均为 0，不能标记为现场运行。

- 全量自动测试：通过 `297` 项，失败 `0` 项，跳过 `0` 项。
- 本批专项测试：通过 `36` 项。
- 未连接真实 PLC。
- UnloadReport、CompRemoval 的真实地址和数据仍为待现场验收。
- CodeReplace 的临时文件读取、CSV 改写、MES 出站和统计未放入 DevicePlugin，
  继续等待 T-01 决策。

验收状态：

| 项目 | 状态 |
| --- | --- |
| 旧项目三个类完整阅读 | 通过 |
| CodeReplace 9 个真实地址 | 通过 |
| CodeReplace 多数组读取顺序 | 通过 |
| 物料消耗量缩放与过滤 | 通过 |
| CodeReplace 原始结果码回写 | 通过 |
| 下料/零部件下机代码能力 | 通过 |
| 未配置实例的空地址行为 | 通过 |
| 临时数据文件和跨插件替换 | 未迁入 DevicePlugin |
| 全量回归 | 通过 |
| UnloadReport 真实现场地址/数据 | 未取得，待验收 |
| CompRemoval 真实现场地址/数据 | 未取得，待验收 |

## 2. 代码落点

| 内容 | 新实现 |
| --- | --- |
| `CodeReplace` | `121.Plugins/02.Device/PLC/CommunicationUnits/ComUnit_CodeReplace.cs` |
| `UnloadReport` | `121.Plugins/02.Device/PLC/CommunicationUnits/ComUnit_UnloadReport.cs` |
| `CompRemoval` | `121.Plugins/02.Device/PLC/CommunicationUnits/ComUnit_CompRemoval.cs` |
| 选项和运行装配 | `CommunicationUnits/ComUnitOptions.cs`、`Runtime/PlcRuntimeFactory.cs` |
| CodeReplace 事件载荷 | `CommunicationUnits/CommunicationUnitSignals.cs` |
| 旧配置快照测试 | `LegacyPlcConfigurationSnapshot.cs` |
| 专项测试 | `ComUnitCodeReplaceTests.cs`、`ComUnitUnloadReportTests.cs`、`ComUnitCompRemovalTests.cs` |

## 3. CodeReplace 真实地址

旧现场存在 1 个 `CodeReplace` 实例，`IsReset=True`。

| 属性 | 地址 | 类型/方向 | AT/LI/LL |
|---|---|---|---|
| `Addr_TriggerReadData` | `GXL_D.CCD1[4]` | DINT，R/W，复位 `0` | 1/0/1 |
| `Addr_ReadCodeData` | `S GXL_D.S1` | STRING，R | 1/0/1 |
| `Addr_ReadNumData` | `S GXL_D.S2` | STRING，R | 1/0/1 |
| `Addr_CodeScanTime` | `S GXL_MES_DianXinData.S_Data[8]` | STRING，R | 1/0/1 |
| `Addr_MaterialCode` | `S GXL_MES_DianXinData.S_Data[1..7]` | STRING，R | 2/1/7 |
| `Addr_MaterialUseQty` | `GXL_MES_DianXinData.D_Data[0..6]` | DINT，R | 2/0/7 |
| `Addr_MaterialUseUp` | `GXL_MES_DianXinData.D_Data[7..13]` | DINT，R | 2/7/7 |
| `Addr_BatteryNGType` | `GXL_MES_DianXinData.D_Data[14]` | DINT，R | 1/0/1 |
| `Addr_ReadFinish` | `GXL_D.CCD1[34]` | DINT，W | 1/0/1 |

测试保留旧 `AddrInfo` 中的 `LabelList`、`AddressType`、`LabelIndex`、`LabelLength`，
没有把复合数组拆成字符串后重拼。

## 4. CodeReplace 行为

读取顺序：

```text
Addr_TriggerReadData
→ Addr_ReadCodeData
→ Addr_ReadNumData
→ Addr_CodeScanTime
→ Addr_MaterialCode
→ Addr_MaterialUseQty
→ Addr_MaterialUseUp
→ Addr_BatteryNGType
```

保留规则：

1. 触发只接受 `int == 1`。
2. `IsReset=true` 时先向触发地址写 `"0"`。
3. 复位写失败时停止后续读取并返回 `false`。
4. 五个扩展地址必须全部有效；缺少任一槽则不读取任何扩展数组。
5. 基础条码/编码读取失败时不读取扩展地址。
6. 扩展读取按固定顺序短路，后续未读地址不会被伪造。
7. 物料码、消耗量、完成标志三数组长度不一致时，事件仍发布，但扩展数组为 `null`。
8. 长度一致时逐项处理：物料码为空、完成标志为空或消耗量无法解析，只丢弃该项。
9. 有效消耗量按 `PLC数值 / 100.0` 转成字符串，保留旧当前区域格式。
10. 重复触发不去重。

发布事件 `CodeReplaceReceived` 包含：

- 事件时间。
- `BatteryCode`。
- `BatteryNum`。
- 扫码时间。
- 物料码、缩放后的消耗量、完成标志数组。
- 电芯 NG 类型。

`Addr_ReadFinish` 写业务返回的原始结果码，已测试 `"1"`、`"2"`、`"3"` 均不转码。

## 5. T-01 跨插件边界

旧 `MainForm.ReplaceColumnValue` 还负责：

- 根据 `BatteryNum` 读取临时 CSV。
- 解析表头、极性和层数。
- 将裸电芯条码替换为 `BatteryCode`。
- 删除/移动层数与对齐度列。
- 写正式电芯与 NG 数据文件。
- 组出站报文、入统计队列并写 PLC 完成码。

这些行为没有迁入 DevicePlugin。当前 DevicePlugin 只发布 CodeReplace 请求数据，
保留后续替换所需字段；T-01 未关闭前不实现临时文件读取、文件改写、MES 请求或统计。

本批代码没有 `File`、`Directory`、`HttpClient`、`MesClient` 或 `MesParam` 调用。

## 6. UnloadReport

真实旧配置：

- 现场实例数：0。
- 现场地址：无。

保留代码地址槽：

| 属性 | 方向 |
| --- | --- |
| `Address_Unload` | R/W，触发 `1` 后复位 `0` |
| `Address_Code` | R |
| `Address_Qty` | R |
| `Address_FeedType` | R |
| `Address_UnloadResult` | W |

执行顺序：

```text
下料触发 → 条码 → 物料余量 → 物料类型
```

读取成功后发布 `UnloadSignalReceived`，`DataType=0`。物料余量保持 PLC 原始字符串，
不应用 `/100.0`；物料类型按整数转换成 `EScanType`。非法类型保持旧异常语义，并
将单元标记为 `Faulted`。

参数 `IsSendUnloadResult=true` 时，`Write` 将原始结果码写入
`Address_UnloadResult`。

## 7. CompRemoval

真实旧配置：

- 现场实例数：0。
- 现场地址：无。

保留代码地址槽：

| 属性 | 方向 |
| --- | --- |
| `Address_Removal` | R/W，触发 `1` 后复位 `0` |
| `Address_Code` | R |
| `Address_State` | R |
| `Address_FeedType` | R |
| `Address_RemovalResult` | W |

执行顺序：

```text
下机触发 → 条码 → 零部件状态 → 零部件类型
```

读取成功后发布 `UnloadSignalReceived`，`DataType=1`。零部件状态保持原始字符串，
不缩放；类型非法时标记 `Faulted`。`IsSendRemovalResult=true` 时写原始结果码。

UnloadReport 和 CompRemoval 的模拟测试地址均使用 `test.*` 前缀，只用来说明代码
能力，不是生产 PLC 标签。

## 8. 旧返回与异常细节

保留并测试：

- 触发地址未配置时两个未启用单元 `Execute` 返回初始 `true` 且不访问 PLC。
- 触发读取失败、空数组或非整数时，不进入后续分支。
- 下料/下机复位写失败不会阻止后续读取；后续读取成功可覆盖该失败结果。
- 三条后续数组读取都会尝试，最终结果按三者与运算。
- 非法物料/零部件类型会抛出异常，不能被无事件订阅者吞掉。
- 结果地址缺失或结果为空时遵循旧 `Write` 返回语义。

## 9. 模拟 PLC 测试

| 场景 | CodeReplace | UnloadReport | CompRemoval | 结果 |
| --- | --- | --- | --- | --- |
| 真实 CodeReplace 地址对拍 | 通过 | 不适用 | 不适用 | 通过 |
| 未配置现场地址 | 空配置行为 | 空配置行为 | 空配置行为 | 通过 |
| 多数组读取顺序 | 通过 | 不适用 | 不适用 | 通过 |
| 数组长度不一致 | 通过 | 通过 | 通过 | 通过 |
| 物料消耗量缩放/过滤 | 通过 | 不适用 | 不适用 | 通过 |
| 下料/下机事件 | 不适用 | `DataType=0` | `DataType=1` | 通过 |
| 原始结果码 | `"1"/"2"/"3"` | `"2"` | `"2"` | 通过 |
| 复位失败与读取覆盖 | 通过 | 通过 | 通过 | 通过 |
| 非法类型 Faulted | 不适用 | 通过 | 通过 | 通过 |
| 重复 CodeReplace 触发 | 不去重 | 不适用 | 不适用 | 通过 |

## 10. 自动验证

构建和全量测试：

```text
dotnet test .\121MES.Next.sln --nologo --no-restore
```

结果：

```text
通过: 297
失败: 0
跳过: 0
总计: 297
```

本批专项：

```text
通过: 36
失败: 0
跳过: 0
总计: 36
```

## 11. 待现场验收

1. `GXL_*` 复合数组的真实 PLC 类型、字符串编码、数组长度和分组布局。
2. CodeReplace 的 PLC 与临时 CSV 生成时序、替换完成后回写 `Addr_ReadFinish` 的时序。
3. T-01 对临时文件、正式文件、MES 出站和统计职责的最终归属。
4. UnloadReport 的真实 PLC 标签、数据格式、物料类型值和结果消费时序。
5. CompRemoval 的真实 PLC 标签、状态值、零部件类型值和结果消费时序。
6. 两条未启用单元的实际启用条件、防重复要求和异常恢复策略。

上述项目未取得真实证据前，不得把 UnloadReport 或 CompRemoval 描述为现场已运行，
也不得把 CodeReplace 的文件替换和 MES 闭环描述为已完成。
