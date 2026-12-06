# S3-04 第三批通讯单元迁移验收报告

> 验收日期：2026-12-05（Asia/Shanghai）  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 新项目：`E:\代码\CSharpProjects\121MES.Next`  
> 范围：`ComUnit_CompInstall`、`ComUnit_ObtainProcPar`

## 1. 结论

两个旧通讯类已完整阅读并完成代码级迁移。读取、写入、结果判断、PLC 握手、
缩放、异常路径和旧返回值细节均由模拟 PLC 验证。

- 全量自动测试：通过 `261` 项，失败 `0` 项，跳过 `0` 项。
- 本批专项及端口写队列回归：通过 `29` 项。
- 8 个真实 `CompInstall` 旧配置实例全部逐地址对拍。
- `ObtainProcPar` 的真实 10 标签 `AddrInfo` 和旧 7 参数转换均逐项对拍。
- 两个通讯单元均未加入 MES 请求调用。
- 未连接真实 PLC；现场标签布局和握手时序仍需联调。

验收状态：

| 项目 | 状态 |
| --- | --- |
| 旧项目两类完整阅读 | 通过 |
| 13 个 `CompInstall` 地址槽 | 通过 |
| 8 个实例真实地址对拍 | 通过 |
| 上机条码读取顺序 | 通过 |
| 原始结果码 `"1"/"2"` | 通过 |
| 三类读取触发与工装使用次数 | 通过 |
| PLC 写入次序和旧返回语义 | 通过 |
| `ObtainProcPar` 10 标签/7 参数 | 通过 |
| 参数缩放与英文逗号拼串 | 通过 |
| `.NET 10` 构建与全量回归 | 通过 |
| 真实 PLC 现场读写 | 未执行 |

## 2. 代码落点

| 内容 | 新实现 |
| --- | --- |
| `ComUnit_CompInstall` | `121.Plugins/02.Device/PLC/CommunicationUnits/ComUnit_CompInstall.cs` |
| `ComUnit_ObtainProcPar` | `121.Plugins/02.Device/PLC/CommunicationUnits/ComUnit_ObtainProcPar.cs` |
| 选项、运行装配 | `CommunicationUnits/ComUnitOptions.cs`、`Runtime/PlcRuntimeFactory.cs` |
| 事件载荷 | `CommunicationUnits/CommunicationUnitSignals.cs` |
| 真实快照测试数据 | `tests/121MES.Tests/LegacyPlcConfigurationSnapshot.cs` |
| 单元专项测试 | `ComUnitCompInstallTests.cs`、`ComUnitObtainProcParTests.cs` |
| 端口写队列测试 | `ThirdBatchCommunicationUnitPollingTests.cs` |

## 3. 职责边界

`ComUnit_CompInstall` 只负责 PLC 信号、数据读取、事件发布和 PLC 回写：

- 扫码信号发布 `ScanSignalReceived`。
- 上机条码发布 `InstallCodeReceived`。
- 下机数据发布 `UnloadSignalReceived`，`DataType=1`。
- 工装使用次数发布 `UnloadSignalReceived`，`DataType=2`。

这些事件由后续业务/MesPlugin 消费。本批没有加入 `MesClient`、`MesParam`、HTTP
请求、生产模式判断或 MES 报文构造。

## 4. 真实旧配置对拍

### 4.1 CompInstall 公共配置

8 个现场实例均保留：

| 字段 | 旧值 |
| --- | --- |
| `IsReset` | `true` |
| `FoolProofTime` | `5000 ms` |
| `CodeLength` | `5` |
| `IsSendInstallResult` | `true` |
| `IsSendCode` | `true` |
| `IsSendQty` | `true` |
| `IsSendRemovalResult` | `true` |
| `UploadToolUsageTimeSpan` | `3600 s` |

### 4.2 8 个实例地址

| 顺序 | 类型/设备号 | 读/复位地址 | 写地址 |
|---:|---|---|---|
| 21 | `AnoTabCut` / 0 | `BMQ_MES[20]`、`[21]`、`Code[2]`、`[25]`、`Code[7]`、`[27]`、`[26]` | `[120]`、`Code[52]`、`[121]`、`[122]`、`[123]`、`[125]` |
| 22 | `AnoElecCut` / 0 | `BMQ_MES[30]`、`[31]`、`Code[3]`、`[35]`、`Code[8]`、`[37]`、`[36]` | `[130]`、`Code[53]`、`[131]`、`[132]`、`[133]`、`[135]` |
| 23 | `CatTabCut` / 0 | `AMQ_MES[20]`、`[21]`、`Code[2]`、`[25]`、`Code[7]`、`[27]`、`[26]` | `[120]`、`Code[52]`、`[121]`、`[122]`、`[123]`、`[125]` |
| 24 | `CatElecCut` / 0 | `AMQ_MES[30]`、`[31]`、`Code[3]`、`[35]`、`Code[8]`、`[37]`、`[36]` | `[130]`、`Code[53]`、`[131]`、`[132]`、`[133]`、`[135]` |
| 25 | `C_SepaCut` / 1 | `CDP_MES[40]`、`[41]`、`Code[4]`、`[45]`、`Code[9]`、`[47]`、`[46]` | `[140]`、`Code[54]`、`[141]`、`[142]`、`[143]`、`[145]` |
| 26 | `D_SepaCut` / 1 | `DDP_MES[40]`、`[41]`、`Code[4]`、`[45]`、`Code[9]`、`[47]`、`[46]` | `[140]`、`Code[54]`、`[141]`、`[142]`、`[143]`、`[145]` |
| 27 | `E_SepaCut` / 1 | `EDP_MES[40]`、`[41]`、`Code[4]`、`[45]`、`Code[9]`、`[47]`、`[46]` | `[140]`、`Code[54]`、`[141]`、`[142]`、`[143]`、`[145]` |
| 28 | `CodeTapeCut` / 1 | `EDP_MES[200]`、`[201]`、`Code[40]`、`[205]`、`Code[45]`、`[207]`、`[206]` | `[250]`、`Code[90]`、`[251]`、`[252]`、`[253]`、`[255]` |

读地址列顺序对应：

```text
Address_Acq
Address_Install
Address_ComponentCode
Address_Removal
Address_RemovalCode
Address_RemovalState
Address_RemovalQty
```

写地址列顺序对应源属性：

```text
Address_InstallResult
Address_Data
Address_MaxQty
Address_AlertQty
Address_UsedQty
Address_RemovalResult
```

实际成功上机写回顺序仍由代码决定，为：

```text
Address_MaxQty
→ Address_AlertQty
→ Address_UsedQty
→ Address_Data
→ Address_InstallResult
→ Address_ComponentCode=""
```

### 4.3 ObtainProcPar 真实地址

`Address_ObtainPar` 保留为一个 `AddrInfo`，其真实 10 个标签为：

```text
ZJ_MES_XiaFa[0]
ZJ_MES_XiaFa[3]
ZJ_MES_XiaFa[6]
ZJ_MES_XiaFa[7]
AMQ_MES_XiaFa[0]
AMQ_MES_XiaFa[3]
AMQ_MES_XiaFa[4]
BMQ_MES_XiaFa[0]
BMQ_MES_XiaFa[3]
BMQ_MES_XiaFa[4]
```

单元没有拆散 `LabelList`；仍将该旧地址对象直接交给 `PLC.dll`。

## 5. CompInstall 业务语义

### 5.1 读取和防呆

1. `Address_Acq`：读 `1`，先复位 `0`，再判断与上机分支共享的防呆时间。
2. `Address_Install`：读 `1`，先复位 `0`；通过防呆后读取
   `Address_ComponentCode`。
3. 条码必须非空且长度 `>= CodeLength`；否则不发布上机事件。
4. `Address_Removal`：读 `1`，复位 `0`，随后固定先读
   `Address_RemovalCode`，再读 `Address_RemovalState`。
5. 工装使用跟踪开启且周期 `> 3600 s` 后，先读条码、再读已使用次数，
   随后向 `Address_RemovalQty` 写 `"0"`。

旧实现中扫码与上机共用同一防呆时间，本批保留该行为并增加专项测试；没有擅自改成
两个独立计时器。

读取失败时的异常返回语义也保留：各分支读取失败且未取得整数时，
`Execute` 的初始返回值不会在对应分支内被改写。

### 5.2 上机原始结果码

`Address_InstallResult` 写入调用方提供的原始结果，不在通讯单元内转码：

- `"1"`：仅此时处理最大、预警、已使用次数和零部件条码。
- `"2"`：跳过配额与条码写入，但仍按 `IsSendInstallResult` 写原始 `"2"`。
- 其它非空结果：若前序写入状态允许，也保持原值写回。

成功结果 `"1"` 会无条件尝试清空 `Address_ComponentCode`，历史实现不检查该清空
写入的返回值；本批保留。

### 5.3 旧返回与写入细节

以下容易在重构中误改的行为已保留并测试：

- 最大、预警、已使用三次写入不因前一次失败而中止。
- 后一次写入成功可以覆盖前一次失败产生的局部 `false`。
- 已使用次数失败时跳过条码和上机结果，但仍执行条码清空并开启工装跟踪。
- 数据长度不足时跳过配额、条码和上机结果，但仍执行成功码对应的条码清空。
- 下机结果在 `data == null` 时写 `Address_RemovalResult`。

## 6. ObtainProcPar 业务语义

旧 `GetProcessPar()` 实际只产生 7 个值：

```text
CatTier_Std
AnoTier_Std
SepaTension_Std * 100
CatFeedLength_Std * 100
CatCoilTension_Std * 100
AnoFeedLength_Std * 100
AnoCoilTension_Std * 100
```

后 5 项使用 `"f0"` 格式化。最终使用英文逗号 `","` 调用一次
`Address_ObtainPar` 的 `Write`。

现场存在两项未由本批擅自修正的既有限制：

1. `Address_ObtainPar` 有 10 个标签，而调用方只产生 7 个值。
2. `SysParam.Enable_ObtainParam=False`，当前没有现场下发入口。

因此本批只保证旧转换和单地址写入语义一致，不把 10 标签写成当前已验证可用，
也没有补造 3 个参数或拆分地址。

## 7. 模拟 PLC 测试

测试使用 `LegacyPlcSimulator` 保存地址读数、模拟读写失败、异常和完整操作序列：

| 场景 | CompInstall | ObtainProcPar | 结果 |
| --- | --- | --- | --- |
| 8 个实例逐地址对拍 | 通过 | 10 标签对拍 | 通过 |
| 扫码/上机共享防呆 | 通过 | 不适用 | 通过 |
| 上机条码读取顺序 | 通过 | 不适用 | 通过 |
| 短条码抑制 | 通过 | 不适用 | 通过 |
| 下机条码→状态 | 通过 | 不适用 | 通过 |
| 工装次数清零 | 通过 | 不适用 | 通过 |
| 原始结果码 `"1"/"2"` | 通过 | 不适用 | 通过 |
| 写入失败覆盖/短路细节 | 通过 | 通过 | 通过 |
| 空地址、空数据 | 通过 | 通过 | 通过 |
| 通信异常 Faulted | 通过 | 通过 | 通过 |
| 端口执行与 FIFO 写队列 | 通过 | 通过 | 通过 |

## 8. 自动验证

构建和全量测试：

```text
dotnet test .\121MES.Next.sln --nologo --no-restore
```

结果：

```text
通过: 261
失败: 0
跳过: 0
总计: 261
```

本批专项筛选：

```text
通过: 29
失败: 0
跳过: 0
总计: 29
```

## 9. 未覆盖边界

以下项目必须留待真实 PLC 联调：

1. 10 个 `Address_ObtainPar` 标签的实际数据类型、分组长度和 PLC 工程映射。
2. 8 个 `CompInstall` 数据块的数组布局、字符串编码和物理偏移。
3. 上机、下机、条码清空和结果码的真实 PLC 消费时序。
4. 工装使用次数清零失败后的现场恢复方式。
5. MesPlugin 消费上机/下机事件后的接口调用、生产模式判断和失败放行。
6. 旧传输日志/设备日志在新日志服务中的最终落盘兼容。

本报告不得作为真实生产 PLC 协议已验收的证明。
