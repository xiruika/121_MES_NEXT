# MES 接口报文捕获状态（S0-03）

> 状态日期：2026-12-05  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 总体结果：`SourceDerived` 12/12；`Captured` 0/12  
> 本任务未启动旧程序，未向真实 MES 发送请求。

## 1. 结论

12 个接口均已在旧源码中完成静态取证，但没有任何接口取得可用于 fixture 的真实 MES 请求/响应捕获。

造成该结果的原因：

1. 本次验收要求不发送真实 MES 请求。
2. 旧项目目录内未找到 `MES接口调用日志` CSV 或同等请求/响应记录。
3. 未发现可证明对应当前旧源码版本的真实 MES 捕获文件。
4. 因此不能把静态推导报文标记为 `Captured`，也不能补写未经证实的 MES 返回值。

fixture 中的 `responseJson` 统一为 `null`。这是明确的“未取得响应”标记，不是 MES 返回空对象，也不是通过运行失败形成的捕获。

## 2. 状态矩阵

| 序号 | 接口 | fixture | 请求模型 | 响应实测 | 状态 | 说明 |
|---:|---|---|---|---|---|---|
| 1 | UserLoginVerify | [01_UserLoginVerify.json](MesApiFixtures/01_UserLoginVerify.json) | SourceDerived | 未取得 | `SourceDerived` | 账号、密码已脱敏 |
| 2 | ObtainProcessingInformation | [02_ObtainProcessingInformation.json](MesApiFixtures/02_ObtainProcessingInformation.json) | SourceDerived | 未取得 | `SourceDerived` | 请求仅有公共字段 |
| 3 | MachStatusReport | [03_MachStatusReport.json](MesApiFixtures/03_MachStatusReport.json) | SourceDerived | 未取得 | `SourceDerived` | 状态值来自旧调用字段 |
| 4 | MachAlarmReport | [04_MachAlarmReport.json](MesApiFixtures/04_MachAlarmReport.json) | SourceDerived | 未取得 | `SourceDerived` | 保留 `alarmList` 层级 |
| 5 | FeedingReport | [05_FeedingReport.json](MesApiFixtures/05_FeedingReport.json) | SourceDerived | 未取得 | `SourceDerived` | 自动扫码路径的 `qty` 为 `null` |
| 6 | UnloadReport | [06_UnloadReport.json](MesApiFixtures/06_UnloadReport.json) | SourceDerived | 未取得 | `SourceDerived` | 保留 `isconsumption` 旧拼写 |
| 7 | MachProcParamCollect | [07_MachProcParamCollect.json](MesApiFixtures/07_MachProcParamCollect.json) | SourceDerived | 未取得 | `SourceDerived` | 保留 `contaienr` 旧拼写 |
| 8 | ComponentInstallation | [08_ComponentInstallation.json](MesApiFixtures/08_ComponentInstallation.json) | SourceDerived | 未取得 | `SourceDerived` | 保留嵌套 `partsNoList` |
| 9 | ComponentRemoval | [09_ComponentRemoval.json](MesApiFixtures/09_ComponentRemoval.json) | SourceDerived | 未取得 | `SourceDerived` | 保留嵌套 `partsNoList` |
| 10 | ToolingUsage | [10_ToolingUsage.json](MesApiFixtures/10_ToolingUsage.json) | SourceDerived | 未取得 | `SourceDerived` | 保留 `useTimes` |
| 11 | InboundCheckAndData | [11_InboundCheckAndData.json](MesApiFixtures/11_InboundCheckAndData.json) | SourceDerived | 未取得 | `SourceDerived` | 响应字段名为 `serialNoList` |
| 12 | OutboundCheckAndData | [12_OutboundCheckAndData.json](MesApiFixtures/12_OutboundCheckAndData.json) | SourceDerived | 未取得 | `SourceDerived` | 保留多处大写字段名 |

## 3. Fixture 约定

每个 fixture 都包含：

- `interfaceName`
- `dataSource`
- `evidenceTime`
- `isRealCapture`
- `captureStatus`
- `sourceLocations`
- `requestJson`
- `responseJson`
- `responseUnavailableReason`
- `redactions`
- `fixtureNotes`

所有 fixture 共用以下约定：

- 尖括号 `<>` 内容是待替换占位值，不是真实生产数据。
- `requestJson` 的字段集合、大小写、数组层级来自旧实体类。
- `responseJson: null` 表示没有真实响应，不表示 MES 返回 JSON `null`。
- `isRealCapture` 全部为 `false`。
- `captureStatus` 全部为 `SourceDerived`。
- 登录 fixture 的账号和密码为脱敏占位值。
- 不包含 RabbitMQ 报文。
- 不包含 `UploadLimitVerify` 或 `UploadNGPicture`。

## 4. 取证证据

源码证据：

| 文件 | 证据 |
|---|---|
| `MesMoudle/MesInterface.cs` | 方法名、URL 字段、同步 HTTP 调用、`transId`、异常和日志 |
| `MesMoudle/HttpUtil.cs` | POST、JSON 请求头、UTF-8、15 秒超时 |
| `MesMoudle/MesParam.cs` | URL 配置字段和 XML 加载位置 |
| `MesMoudle/MesParamSet.cs` | 所有公共/私有字段、C# 类型、嵌套层级 |
| `Enity/ExtensionHelper.cs` | 默认 `JsonConvert.SerializeObject` |
| `MESAPP/MainForm.cs` | 全部 MES 调用位置和业务条件 |
| `DataSet/ParamSet.cs` | MES 接口日志字段和 CSV 列定义 |

捕获证据：

| 检查项 | 结果 |
|---|---|
| 旧项目内真实 MES 接口日志 CSV | 未找到 |
| 可归属当前源码版本的请求/响应记录 | 未找到 |
| 本次真实 MES 请求 | 未执行 |
| 可标记为 `Captured` 的接口 | 0 |

## 5. 已执行的静态校验

- 逐项核对 12 个正式接口，排除两个空实现。
- 核对 12 个 URL 配置字段与方法内读取位置。
- 核对公共请求字段 8 个、公共响应字段 4 个。
- 核对所有接口私有字段及嵌套集合字段。
- 保留旧源码中的异常大小写与拼写：`contaienr`、`BomVesion`、`tureTemp`、`istextCell`、`ProductionMode`、`ProductConsume`、`TextValue` 等。
- 核对 `transId` 实现为 17 位时间 + 5 位补零随机数，无点号。
- 核对所有业务日期为 `yyyy-MM-dd HH:mm:ss` 字符串。
- 核对同步 HTTP POST 超时为 15 秒。
- 核对业务成功条件为 `resultCode == "0"`。
- 对 12 个 fixture 执行 JSON 语法校验。

## 6. 尚未完成/需要真实授权的取证

以下工作没有在本任务中执行：

- 用真实测试账号向 MES 发起 12 个接口请求。
- 从 MES 侧导出对应请求/响应日志。
- 在明确授权下用抓包或旁路网关获取真实 HTTP 报文。
- 将任何接口状态从 `SourceDerived` 升级为 `Captured`。

升级为 `Captured` 的最低证据要求：

1. 能确认请求由指定旧源码版本发出。
2. 同时保存请求 JSON 和 MES 响应 JSON。
3. 保存捕获日期、时间、endpoint 和旧源码调用位置。
4. 对账号、密码等敏感字段完成脱敏，并保留脱敏说明。
5. 不修改旧字段名称、类型或嵌套层级。

在上述证据取得前，所有接口必须继续保持 `SourceDerived`，不得虚构完成状态。
