# 旧 MES 接口契约取证（S0-03）

> 取证日期：2026-12-05  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 取证状态：`SourceDerived`（12/12）  
> 真实报文捕获：0/12  
> 本任务未启动旧程序，未向真实 MES 发送请求。

## 1. 结论与范围

本文只固化旧项目现有 MES HTTP 契约，不开发新 MES 客户端，不开发 `MesPlugin`。

- 12 个正式接口均通过 `MesInterface.HttpPost<T>` 同步调用 `HttpUtil.Post`。
- 12 个接口均使用 HTTP `POST`，请求体编码为 UTF-8，`Content-Type: application/json`。
- 请求与响应的 JSON 字段名均直接采用 C# 成员名，没有 `JsonProperty` 改名，也没有全局命名策略。
- 所有实体均未使用 `[Required]` 或可空引用类型；`string`、`List<T>` 在反序列化缺字段时为 `null`。
- 业务成功统一按 `resultCode == "0"` 判断。`DeserializeObject` 非空只表示报文可解析，不表示业务成功。
- 旧代码没有校验响应 `transId` 与请求 `transId` 是否一致；相关判断已被注释。
- 正式通信渠道是 HTTP。RabbitMQ 相关调用为注释代码，不属于正式契约。
- `UploadLimitVerify`、`UploadNGPicture` 为 `return null` 空实现，本契约不计为真实接口。
- 未发现可作为真实捕获的旧 MES 请求/响应日志；所有 fixture 均标记为 `SourceDerived`。

### 1.1 接口总览

| 接口 | 旧方法名 | URL 配置字段 | 请求实体 | 响应实体 | 主要触发位置 |
|---|---|---|---|---|---|
| UserLoginVerify | `UserLoginVerify(UserLoginVerifyDataKit)` | `UserLoginVerifyIAddr` | `UserLoginVerifyDataKit` | `LoginVerifyResponseDataKit` | `MainForm.cs:874-907`、`5653-5705` |
| ObtainProcessingInformation | `ObtainProcessingInformation(ObtainProcessingInfoDataKit)` | `ObtainProcessingInfoIAddr` | `ObtainProcessingInfoDataKit` | `ObtainProceInfoResponseDataKit` | `MainForm.cs:5735-5758` |
| MachStatusReport | `MachStatusReport(MachStatusReportDataKit)` | `MachStatusReportIAddr` | `MachStatusReportDataKit` | `MesResponseDataKit` | `MainForm.cs:3809-3834`、`6140-6158` |
| MachAlarmReport | `MachAlarmReport(MachAlarmReportDataKit)` | `MachAlarmReportIAddr` | `MachAlarmReportDataKit` | `MesResponseDataKit` | `MainForm.cs:3838-3876` |
| FeedingReport | `FeedingReport(FeedingReportDataKit)` | `FeedingReportIAddr` | `FeedingReportDataKit` | `FeedingResponseDataKit` | `MainForm.cs:4833-4868`、`5127-5173` |
| UnloadReport | `UnloadReport(UnloadReportDataKit)` | `UnloadReportIAddr` | `UnloadReportDataKit` | `MesResponseDataKit` | `MainForm.cs:3975-4054` |
| MachProcParamCollect | `MachProcParamCollect(MachProcParCollDataKit)` | `MachProcParamCollectIAddr` | `MachProcParCollDataKit` | `MesResponseDataKit` | `MainForm.cs:4420-4461` |
| ComponentInstallation | `ComponentInstallation(ComponentInstallDataKit)` | `ComponentInstallationIAddr` | `ComponentInstallDataKit` | `CompInstallResponseDataKit` | `MainForm.cs:4199-4285`、`4670-4831`、`5289-5375` |
| ComponentRemoval | `ComponentRemoval(ComponentRemovalDataKit)` | `ComponentRemovalIAddr` | `ComponentRemovalDataKit` | `MesResponseDataKit` | `MainForm.cs:3975-4054`、`6161-6186` |
| ToolingUsage | `ToolingUsage(ToolingUsageDataKit)` | `ToolingUsageIAddr` | `ToolingUsageDataKit` | `MesResponseDataKit` | `MainForm.cs:3975-4054`、`6285-6309` |
| InboundCheckAndData | `InboundCheckAndData(InboundCheckDataKit)` | `InboundCheckAndDataIAddr` | `InboundCheckDataKit` | `InboundResponseDataKit` | `MainForm.cs:4363-4416`、`4582-4622`、`6702-6730` |
| OutboundCheckAndData | `OutboundCheckAndData(OutboundCheckDataKit)` | `OutboundCheckAndDataIAddr` | `OutboundCheckDataKit` | `MesResponseDataKit` | `MainForm.cs:4420-4542`、`4582-4651`、`6617-6661` |

## 2. 旧源码证据

| 证据文件 | 取证用途 |
|---|---|
| `MesMoudle/MesInterface.cs` | 12 个方法、URL 字段、同步调用、`transId`、异常映射、日志 |
| `MesMoudle/HttpUtil.cs` | HTTP 方法、请求头、编码、超时 |
| `MesMoudle/MesParam.cs` | URL 配置字段与配置文件加载 |
| `MesMoudle/MesParamSet.cs` | 请求/响应实体、字段名、类型、继承关系、嵌套层级 |
| `Enity/ExtensionHelper.cs:417-425` | `JsonConvert.SerializeObject(param)` 默认序列化 |
| `MESAPP/MainForm.cs` | 全部调用位置、触发条件、业务成功/失败处理 |
| `DataSet/ParamSet.cs:638-688` | 接口日志字段、日志路径和 CSV 列 |
| `MESAPP/bin/Debug/SysConfig/MesParam/MesParam.xml` | 旧调试配置中的 URL 字段值 |

取证时已检查上述源码和配置文件的 OneDLP 文件头，均为普通明文，无 `%ONEDLP_HEADER%`。

### 2.1 `MainForm.cs` 全部正式 MES 调用位置

| 行号 | 接口 | 调用路径/用途 |
|---:|---|---|
| 900 | UserLoginVerify | MES 监控线程，刷卡权限校验 |
| 3830 | MachStatusReport | MES 监控线程，状态变化或周期上报 |
| 3874 | MachAlarmReport | MES 监控线程，报警事件上报 |
| 4002 | UnloadReport | MES 监控线程，设备下料 |
| 4025 | ComponentRemoval | MES 监控线程，零部件下机 |
| 4047 | ToolingUsage | MES 监控线程，零部件寿命 |
| 4266 | ComponentInstallation | MES 监控线程，PLC 触发的零部件上机 |
| 4401 | InboundCheckAndData | MES 监控线程，正常在线入站 |
| 4460 | MachProcParamCollect | MES 监控线程，出站前过程参数采集 |
| 4499 | OutboundCheckAndData | MES 监控线程，正常在线出站 |
| 4612 | InboundCheckAndData | 离线数据恢复在线后的入站重放 |
| 4636 | OutboundCheckAndData | 离线数据恢复在线后的出站重放 |
| 4783 | ComponentInstallation | 零部件输入框 `TextChanged` 路径；旧代码缺少在线判断 |
| 4851 | FeedingReport | 输入扫码码处理中的自动上料分支 |
| 5154 | FeedingReport | `FeedingReport_Click` 手动上料按钮 |
| 5362 | ComponentInstallation | `ComponentInstall_Click` 零部件上机按钮 |
| 5686 | UserLoginVerify | 员工密码登录按钮 |
| 5750 | ObtainProcessingInformation | 获取参数与工单按钮 |
| 6133 | UnloadReport | 接口手动测试按钮 |
| 6154 | MachStatusReport | 接口手动测试按钮 |
| 6182 | ComponentRemoval | 接口手动测试按钮 |
| 6305 | ToolingUsage | 接口手动测试按钮 |
| 6657 | OutboundCheckAndData | 接口手动测试按钮 |
| 6695 | MachProcParamCollect | 接口手动测试按钮 |
| 6726 | InboundCheckAndData | 接口手动测试按钮 |
| 6753 | MachAlarmReport | 接口手动测试按钮 |

另有 `MainForm.cs:2642` 调用 `UploadNGPicture`，但该方法在 `MesInterface.cs:122-125` 为 `return null` 空实现，不纳入正式接口契约。

## 3. 公共通信契约

### 3.1 调用链

```text
MainForm
  -> MesInterface.<InterfaceMethod>(request)
  -> MesInterface.HttpPost<T>(interfaceName, interfaceAddr, request, request.transId)
  -> IOExtension.ConvertJsonStr(request)
  -> HttpUtil.Post(interfaceAddr, requestJson)
  -> JsonConvert.DeserializeObject<T>(responseJson)
```

`HttpPost<T>` 是同步方法。所有请求在调用方当前线程中完成；本契约不改变该时序。

### 3.2 URL 配置

- 配置类：`MesParam`
- 配置位置：`PublicVar.Instance.GetConfigPath() + "MesParam\\MesParam.xml"`
- 每个接口使用独立完整 URL 字段，调用 `HttpUtil.Post` 时不拼接路径。
- `MesServerAddr` 只由配置界面读写，未被这 12 个接口调用使用。
- 旧调试配置中的 endpoint 分为两个前缀：
  - `/api/luoto-mes/IotController/`
  - `/api/equipment-service/IotController/`

| 接口 | URL 配置字段 | 旧配置 endpoint 路径 |
|---|---|---|
| UserLoginVerify | `UserLoginVerifyIAddr` | `/api/luoto-mes/IotController/UserLoginVerify` |
| ObtainProcessingInformation | `ObtainProcessingInfoIAddr` | `/api/luoto-mes/IotController/ObtainProcessingInformation` |
| MachStatusReport | `MachStatusReportIAddr` | `/api/equipment-service/IotController/MachStatusReport` |
| MachAlarmReport | `MachAlarmReportIAddr` | `/api/equipment-service/IotController/MachAlarmReport` |
| FeedingReport | `FeedingReportIAddr` | `/api/luoto-mes/IotController/FeedingReport` |
| UnloadReport | `UnloadReportIAddr` | `/api/luoto-mes/IotController/UnloadReport` |
| MachProcParamCollect | `MachProcParamCollectIAddr` | `/api/luoto-mes/IotController/MachProcParamCollect` |
| ComponentInstallation | `ComponentInstallationIAddr` | `/api/equipment-service/IotController/ComponentInstallation` |
| ComponentRemoval | `ComponentRemovalIAddr` | `/api/equipment-service/IotController/ComponentRemoval` |
| ToolingUsage | `ToolingUsageIAddr` | `/api/equipment-service/IotController/ToolingUsage` |
| InboundCheckAndData | `InboundCheckAndDataIAddr` | `/api/luoto-mes/IotController/InboundCheckAndData` |
| OutboundCheckAndData | `OutboundCheckAndDataIAddr` | `/api/luoto-mes/IotController/OutboundCheckAndData` |

### 3.3 HTTP 请求

| 项目 | 旧实现 |
|---|---|
| 请求方式 | `POST` |
| API | `HttpUtil.Post(url, postdata, contentType = "application/json")` |
| 请求头 | `Content-Type: application/json` |
| 编码 | UTF-8 |
| 请求体 | `JsonConvert.SerializeObject(request)` 的默认输出 |
| 超时 | `req.Timeout = 15 * 1000`，即 15 秒 |
| HTTP 状态判断 | 未显式判断；非成功状态由 `GetResponse()` 抛异常 |
| 重试 | 无 |
| 鉴权头 | 未设置 |
| 异步/并发改造 | 无 |

### 3.4 公共请求字段

实体基类：`MesRequestDataKit`

| JSON 字段名 | C# 类型 | 允许为空 | 旧调用中的赋值规则 |
|---|---|---|---|
| `eventType` | `string` | 是 | 12 个业务调用均显式赋 `"E"` |
| `factoryNo` | `string` | 是 | `MesParam.Instance.FactoryNo` |
| `workShopSection` | `string` | 是 | `MesParam.Instance.WorkShopSection` |
| `lineName` | `string` | 是 | `MesParam.Instance.LineName` |
| `transId` | `string` | 是 | 每次调用前调用 `MesClient.GetMesTransId()` |
| `eventTime` | `string` | 是 | `DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")`，少数接口业务对象为 null |
| `eventUser` | `string` | 是 | `OperateName` 非空则用之，否则使用 `MachineNo` |
| `machineNo` | `string` | 是 | `MesParam.Instance.MachineNo` |

所有公共字段均为 public 字段；没有私有后备字段或 JSON 特性。

### 3.5 公共响应字段

实体基类：`MesResponseDataKit`

| JSON 字段名 | C# 类型 | 允许为空 | 旧语义 |
|---|---|---|---|
| `factoryNo` | `string` | 是 | 工厂编号 |
| `transId` | `string` | 是 | 响应交易 ID；旧代码未校验与请求是否一致 |
| `resultCode` | `string` | 是 | 注释定义：`0` 成功、`1` 失败 |
| `resultMsg` | `string` | 是 | 结果说明 |

响应基类成员使用 `get; set;`，但 JSON 名称与成员名完全相同。

### 3.6 `transId` 生成规则

旧实现位于 `MesInterface.cs:297-301`：

```csharp
return DateTime.Now.ToString("yyyyMMddHHmmssfff")
       + random.Next(0, 100000).ToString("00000");
```

特征：

- 长度固定为 22 个字符。
- 前 17 位为本地时间 `yyyyMMddHHmmssfff`。
- 后 5 位为 `0..99999` 的随机十进制数，左侧补零。
- `Random` 实例位于共享 `MesInterface` 对象上。
- 注释写成“时间戳 + '.' + 5 位随机数”，但真实实现没有点号；必须以实现为准。
- 12 个接口均使用同一生成规则，不得自行改变。

### 3.7 日期格式

请求实体只使用字符串日期，没有 `DateTime` 字段或自定义 JsonConverter。

| 字段 | 旧格式 |
|---|---|
| 公共 `eventTime` | `yyyy-MM-dd HH:mm:ss` |
| `collectionTime` | `yyyy-MM-dd HH:mm:ss` |
| `inboundDate` | 旧调用通常为空字符串；读取已有入站时间时使用 `yyyy-MM-dd HH:mm:ss` |
| `outBoundDate` | `yyyy-MM-dd HH:mm:ss` |
| `transId` 时间部分 | `yyyyMMddHHmmssfff` |

没有时区偏移、毫秒或 ISO 8601 `T` 分隔符。

### 3.8 成功、失败与异常映射

`HttpPost<T>` 的本地结果处理：

| 情况 | 旧行为 |
|---|---|
| 请求 JSON 为空 | 返回基类对象，`resultCode = "1"`，`resultMsg = "发送数据为空"` |
| URL 为空 | 返回基类对象，`resultCode = "1"`，`resultMsg = "接口地址为空"` |
| 响应可反序列化为非 null | 标记内部 `ret = true`，保留响应中的 `resultCode` |
| 响应 JSON 反序列化为 null | `resultCode = "1"`，`resultMsg = "返回数据为空"` |
| HTTP/反序列化/其他异常 | `resultCode = "1"`，`resultMsg = "接口调用异常:" + ex.Message` |
| 响应 `transId` 不一致 | 未判断 |

调用方的业务成功条件统一为：

```text
response != null && response.resultCode == "0"
```

业务失败条件统一为：

```text
response == null || response.resultCode != "0"
```

部分流程在 `ProductionMode == 3` 时忽略上述失败并继续业务动作；各接口章节单独记录。

### 3.9 日志

每个请求无论业务成功或失败，都会进入 `finally` 生成 `MesInterfaceLogDataKit`。

| 日志项 | 输出 |
|---|---|
| 时间 | 日志对象创建时的 `DateTime.Now`，CSV 中时间列为 `HH:mm:ss` |
| 调用接口 | 中文接口名 |
| 接口地址 | 实际 URL 字段值 |
| 上传数据 | 请求 JSON；逗号替换为中文逗号 |
| 反馈数据 | 可解析时为响应 JSON；不可解析时为本地 `resultMsg` |
| 调用结果 | `resultCode == "0"` |
| 耗时 | Stopwatch 毫秒数，`f0` |

日志同时发送到：

- `ALogHelper.ReceiveMesLogData(...)`，在内存中保留最多 300 条。
- `Logger.Data.ReceiveTransferData(...)`，在 `PublicVar.IsSaveData` 为真时异步写 CSV。

CSV 文件名：

```text
<root>\<LogDir>\<yyyy-MM-dd>\<MachineNo>_MES接口调用日志 yyyyMMdd.csv
```

CSV 列：

```text
时间,调用接口,接口地址,上传数据,反馈数据,调用结果,耗时(ms)
```

注意：旧日志实现未脱敏。`UserLoginVerify` 的密码登录请求可能被原样写入请求日志。fixture 不复用真实密码，并统一替换为脱敏占位值。

`OptimizeJson` 还会在“数组长度大于 1 且全部为对象”时，把数组对象转成“对象包含数组”的形状。该优化只影响日志，不改变实际 HTTP 请求/响应。

## 4. 逐接口契约

### 4.1 UserLoginVerify

| 项目 | 值 |
|---|---|
| 旧方法 | `public LoginVerifyResponseDataKit UserLoginVerify(UserLoginVerifyDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:127-133` |
| URL 字段 | `MesParam.Instance.UserLoginVerifyIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `UserLoginVerifyDataKit : MesRequestDataKit` |
| 响应实体 | `LoginVerifyResponseDataKit : MesResponseDataKit` |
| fixture | `MesApiFixtures/01_UserLoginVerify.json`（`SourceDerived`） |

公共请求字段：`eventType`、`factoryNo`、`workShopSection`、`lineName`、`transId`、`eventTime`、`eventUser`、`machineNo`。

接口私有请求字段：

| JSON 字段名 | C# 类型 | 允许为空 | 旧值/条件 |
|---|---|---|---|
| `checkType` | `string` | 是 | 刷卡为 `"C"`；密码登录为 `"P"` |
| `userId` | `string` | 是 | 密码登录按钮要求非空；刷卡来自 PLC/登录读取值 |
| `password` | `string` | 是 | `"C"` 模式不赋值，序列化为 `null`；`"P"` 模式要求非空 |
| `productionMode` | `string` | 是 | `MesParam.ProductionMode.ToString()`；旧配置值 1/2/3 |

响应实体字段：

| 层级/JSON 字段名 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| 公共响应字段 | 4 个 `string` | 是 | 见 3.5 |
| `privilegeLevel` | `string` | 是 | 权限等级 |

触发位置与条件：

- `MainForm.cs:874-907`：MES 监控线程发现 `PublicVar.VerifyFlag == true` 时执行。该标志由 `ComUnit_LimitVerify` 读取员工账号后置位。在线时发 `"C"` 模式请求；离线时改为本地 MySQL 权限校验，不发 MES。
- `MainForm.cs:5653-5705`：员工密码登录按钮。账号、密码均非空且在线时发 `"P"` 模式请求；离线时不发 MES，并构造权限等级 `"E"`。

成功/失败：

- 成功：`mesResponse != null && mesResponse.resultCode == "0"`。
- 刷卡校验成功时取 `privilegeLevel` 作为权限。
- 密码登录成功时写当前操作员；失败且 `ProductionMode == 3` 时仍以权限 `"E"` 放行。
- 非 3 模式失败时不更新当前操作员。

日志：中文接口名 `登陆验证`；请求和响应按 3.9 记录。  
日期格式：公共 `eventTime` 为 `yyyy-MM-dd HH:mm:ss`。  
`transId`：每次请求前生成，调用方传入；响应不一致未校验。

### 4.2 ObtainProcessingInformation

| 项目 | 值 |
|---|---|
| 旧方法 | `public ObtainProceInfoResponseDataKit ObtainProcessingInformation(ObtainProcessingInfoDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:135-141` |
| URL 字段 | `MesParam.Instance.ObtainProcessingInfoIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `ObtainProcessingInfoDataKit : MesRequestDataKit` |
| 响应实体 | `ObtainProceInfoResponseDataKit : MesResponseDataKit` |
| fixture | `MesApiFixtures/02_ObtainProcessingInformation.json`（`SourceDerived`） |

公共请求字段：8 个公共字段全部使用。

接口私有请求字段：无。`ObtainProcessingInfoDataKit` 为空派生类。

接口私有响应字段：

| 层级/JSON 字段名 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| `currOprSequenceNo` | `string` | 是 | 当前工序编码 |
| `environParameter` | `List<ObtainEnvironParamDataKit>` | 是 | 环境参数 |
| `environParameter[].parameterNo` | `string` | 是 | 参数编码 |
| `environParameter[].parameterName` | `string` | 是 | 参数描述 |
| `environParameter[].dateType` | `string` | 是 | 数据类型；名称保留旧拼写 `dateType` |
| `environParameter[].uomCode` | `string` | 是 | 单位编码 |
| `environParameter[].toleranceValue` | `string` | 是 | 公差值 |
| `environParameter[].standardValue` | `string` | 是 | 标准值 |
| `environParameter[].uomName` | `string` | 是 | 单位描述 |
| `productParameter` | `List<ObtainProductParamDataKit>` | 是 | 产品参数 |
| `productParameter[]` 子字段 | 见下表 | 是 | `ObtainProductParamDataKit` |
| `equipmentParameter` | `List<ObtainProductParamDataKit>` | 是 | 设备参数 |
| `equipmentParameter[]` 子字段 | 见下表 | 是 | 与产品参数相同实体 |
| `wipOrderData` | `List<ObtainWipOrderDataKit>` | 是 | 工单信息 |
| `wipOrderData[].wipOrderNo` | `string` | 是 | 工单号 |
| `wipOrderData[].productno` | `string` | 是 | 成品编码，保留小写 `no` |
| `wipOrderData[].productName` | `string` | 是 | 成品描述 |
| `wipOrderData[].quantity` | `string` | 是 | 计划数量 |
| `wipOrderData[].BomNo` | `string` | 是 | BOM 编码，保留大写 `B` |
| `wipOrderData[].BomName` | `string` | 是 | BOM 描述 |
| `wipOrderData[].BomVesion` | `string` | 是 | BOM 版本，保留旧拼写 `Vesion` |
| `wipOrderData[].BomList` | `List<ObtainBomDataKit>` | 是 | BOM 物料明细 |
| `wipOrderData[].BomList[].seq` | `string` | 是 | 执行顺序 |
| `wipOrderData[].BomList[].oprsequenceno` | `string` | 是 | 工序编码，全小写 |
| `wipOrderData[].BomList[].oprsequenceName` | `string` | 是 | 工序描述 |
| `wipOrderData[].BomList[].productNo` | `string` | 是 | 物料编码 |
| `wipOrderData[].BomList[].productName` | `string` | 是 | 物料描述 |
| `wipOrderData[].BomList[].unitUsage` | `string` | 是 | 单位用量 |
| `wipOrderData[].BomList[].molecule` | `string` | 是 | 工序用量分子 |
| `wipOrderData[].BomList[].denominator` | `string` | 是 | 工序用量分母 |
| `formulaData` | `List<ObtainFormulaDataKit>` | 是 | 配方信息 |
| `formulaData[].recipeCode` | `string` | 是 | 配方编码 |
| `formulaData[].recipeVersion` | `string` | 是 | 配方版本 |
| `formulaData[].stepParameter` | `List<ObtainStepParamDataKit>` | 是 | 步骤参数集合 |
| `formulaData[].remarksList` | `List<ObtainRemarkDataKit>` | 是 | 工艺配方备注集合 |
| `formulaData[].dieJigList` | `List<ObtainDieJigDataKit>` | 是 | 工模夹具清单 |

`ObtainProductParamDataKit` 字段：

| JSON 字段名 | C# 类型 | 允许为空 |
|---|---|---|
| `parameterNo` | `string` | 是 |
| `Step` | `string` | 是 |
| `parameterName` | `string` | 是 |
| `dateType` | `string` | 是 |
| `uomCode` | `string` | 是 |
| `uomName` | `string` | 是 |
| `toleranceValue` | `string` | 是 |
| `upperValue` | `string` | 是 |
| `lowerValue` | `string` | 是 |
| `standardValue` | `string` | 是 |

`ObtainStepParamDataKit` 字段：

| JSON 字段名 | C# 类型 | 允许为空 |
|---|---|---|
| `stepNo` | `string` | 是 |
| `operationContent` | `string` | 是 |
| `publicTransfer` | `string` | 是 |
| `publicTolerance` | `string` | 是 |
| `disperse` | `string` | 是 |
| `time` | `string` | 是 |
| `nmpInput` | `string` | 是 |
| `nmpTolerance` | `string` | 是 |
| `solutionSpray` | `string` | 是 |
| `cntInput` | `string` | 是 |
| `cntTolerance` | `string` | 是 |
| `lfpInput` | `string` | 是 |
| `lfpTolerance` | `string` | 是 |
| `pvdfInput` | `string` | 是 |
| `pvdfTolerance` | `string` | 是 |
| `spInput` | `string` | 是 |
| `spTolerance` | `string` | 是 |
| `lowerTemp` | `string` | 是 |
| `upperTemp` | `string` | 是 |
| `openingTemp` | `string` | 是 |
| `tureTemp` | `string` | 是 |
| `publicReversal` | `string` | 是 |
| `vacuumPumping` | `string` | 是 |
| `suspend` | `string` | 是 |

`ObtainRemarkDataKit` 字段：`seq`、`remarks`，均为可空 `string`。  
`ObtainDieJigDataKit` 字段：`productno`、`productName`、`quantity`，均为可空 `string`。

触发位置与条件：

- `MainForm.cs:5735-5758`：手动点击获取参数与工单按钮。
- 仅 `MesParam.OnlineState == true` 时发 MES；离线时本地构造失败响应。

成功/失败：

- 成功：响应非 null 且 `resultCode == "0"`。
- 成功时打开参数选择窗体，后续可保存 `currOprSequenceNo` 和 `wipOrderData[*].wipOrderNo`。
- 失败时不打开参数选择窗体。

日志：中文接口名 `获取参数与工单`。  
日期格式：请求公共 `eventTime` 为 `yyyy-MM-dd HH:mm:ss`；响应实体无 `DateTime` 字段。  
`transId`：请求前生成；响应不一致未校验。

### 4.3 MachStatusReport

| 项目 | 值 |
|---|---|
| 旧方法 | `public MesResponseDataKit MachStatusReport(MachStatusReportDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:143-149` |
| URL 字段 | `MesParam.Instance.MachStatusReportIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `MachStatusReportDataKit : MesRequestDataKit` |
| 响应实体 | `MesResponseDataKit` |
| fixture | `MesApiFixtures/03_MachStatusReport.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求字段 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| `status` | `string` | 是 | 旧注释：1 运行、2 暂停、3 待机、4 报警；代码直接发送 `EquipState.ToString()`，未做值域校验 |

响应私有字段：无，仅有公共响应字段。

触发位置与条件：

- `MainForm.cs:3797-3835`：MES 监控线程。
- 仅 `OnlineState == true`。
- 当 `EquipState != LastEquipState`，或距上次上传超过 `UploadStateTimeSpan` 秒时发送。
- 发送前先更新 `LastEquipState` 和 `LastUploadStateTime`。
- 每轮监控循环 `Thread.Sleep(50)`，但请求本身同步。
- 另可由 `MainForm.cs:6140-6158` 的手动测试按钮触发。

成功/失败：

- 监控线程调用后未检查响应；业务失败不会阻止设备状态变化，仅按 3.9 记录日志。
- 手动测试按钮按响应非 null 且 `resultCode == "0"` 显示成功或失败消息。

日志：中文接口名 `设备状态上报`。  
日期格式：`eventTime = yyyy-MM-dd HH:mm:ss`。  
`transId`：请求前生成；响应不一致未校验。

### 4.4 MachAlarmReport

| 项目 | 值 |
|---|---|
| 旧方法 | `public MesResponseDataKit MachAlarmReport(MachAlarmReportDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:151-157` |
| URL 字段 | `MesParam.Instance.MachAlarmReportIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `MachAlarmReportDataKit : MesRequestDataKit` |
| 响应实体 | `MesResponseDataKit` |
| fixture | `MesApiFixtures/04_MachAlarmReport.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求 JSON 层级/字段 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| `alarmList` | `List<MachAlarmMapDataKit>` | 是 | 一个 PLC 报警事件内的报警明细集合 |
| `alarmList[].alarmCode` | `string` | 是 | PLC 报警地址 |
| `alarmList[].status` | `string` | 是 | 上升沿为 `"1"`；否则为 `"2"` |

响应私有字段：无，仅有公共响应字段。

触发位置与条件：

- `MainForm.cs:3838-3876`：MES 监控线程。
- 仅 `OnlineState == true` 且 `EquipAlarmDataList.Count > 0`。
- 监控线程复制并清空报警事件列表，然后每个 `EquipAlarmDataKit` 发一次请求。
- 单个请求可包含多个 `alarmList` 元素。
- 另可由 `MainForm.cs:6733-6757` 的手动测试按钮触发一条报警。

成功/失败：

- 监控线程调用后未检查响应；失败只记录接口日志。
- 手动测试按钮按 `resultCode == "0"` 显示成功或失败消息。

日志：中文接口名 `设备报警上报`。  
日期格式：`eventTime = yyyy-MM-dd HH:mm:ss`。  
`transId`：每个报警事件请求前生成；响应不一致未校验。

### 4.5 FeedingReport

| 项目 | 值 |
|---|---|
| 旧方法 | `public FeedingResponseDataKit FeedingReport(FeedingReportDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:159-165` |
| URL 字段 | `MesParam.Instance.FeedingReportIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `FeedingReportDataKit : MesRequestDataKit` |
| 响应实体 | `FeedingResponseDataKit : MesResponseDataKit` |
| fixture | `MesApiFixtures/05_FeedingReport.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求字段 | C# 类型 | 允许为空 | 旧值/条件 |
|---|---|---|---|
| `labelno` | `string` | 是 | 原材料标签条码 |
| `qty` | `string` | 是 | 自动扫码路径未赋值，序列化为 `null`；手动按钮路径显式赋 `""` |

响应字段：

| JSON 字段名 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| 公共响应字段 | 4 个 `string` | 是 | 见 3.5 |
| `labelNumber` | `string` | 是 | 标签条码 |
| `productNo` | `string` | 是 | 物料编码 |
| `productName` | `string` | 是 | 物料描述 |
| `quantity` | `string` | 是 | 标签数量 |

触发位置与条件：

- `MainForm.cs:4833-4868`：输入扫码码处理中的上料分支。
- `MainForm.cs:5127-5173`：`FeedingReport_Click` 上料按钮分支，且要求物料条码最后字符为数字。
- 两处均要求 `OnlineState == true`。
- 排除 `AnoOrder`、`CatOrder` 两个工单码类型。
- 请求同步发送，发送后继续按扫码单元返回 PLC 结果。

成功/失败：

- 成功：响应非 null 且 `resultCode == "0"`。
- 成功且 `quantity` 非空时，旧代码执行 `double.Parse(quantity) * 100`，格式化为整数后传 PLC。
- 失败且 `ProductionMode != 3` 时，上传结果为失败；模式 3 不阻断。
- `quantity` 非空但非数字时会产生异常，旧契约没有容错。

日志：中文接口名 `设备上料`。  
日期格式：`eventTime = yyyy-MM-dd HH:mm:ss`。  
`transId`：每次请求前生成；响应不一致未校验。

### 4.6 UnloadReport

| 项目 | 值 |
|---|---|
| 旧方法 | `public MesResponseDataKit UnloadReport(UnloadReportDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:167-173` |
| URL 字段 | `MesParam.Instance.UnloadReportIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `UnloadReportDataKit : MesRequestDataKit` |
| 响应实体 | `MesResponseDataKit` |
| fixture | `MesApiFixtures/06_UnloadReport.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求字段 | C# 类型 | 允许为空 | 旧值/条件 |
|---|---|---|---|
| `labelno` | `string` | 是 | `EquipUnloadDataKit.Code` |
| `remainingQty` | `string` | 是 | `EquipUnloadDataKit.Qty` |
| `isconsumption` | `string` | 是 | `remainingQty` 可解析且大于 0 时为 `"2"`；否则为 `"1"` |

响应私有字段：无，仅有公共响应字段。

触发位置与条件：

- `MainForm.cs:3880-4054`：MES 监控线程处理 `EquipUnloadDataList`。
- 仅处理 `DataType == 0`。
- 仅 `OnlineState == true`。
- 对 `DataType == 0` 还要求该扫码类型的 `CodeOnlineFlag == true`；旧注释说明离线时上料的条码在在线下料时跳过 MES 校验。
- 另可由 `MainForm.cs:6114-6137` 手动测试按钮强制触发。

成功/失败：

- 成功：响应非 null 且 `resultCode == "0"`。
- 失败且 `ProductionMode != 3` 时，`unloadResult = false` 并返回 PLC 失败；模式 3 不阻断。
- 成功时清空对应 PLC 材料码及在线标志并保存参数。

日志：中文接口名 `设备下料`。  
日期格式：`eventTime` 取设备下料事件时间，格式 `yyyy-MM-dd HH:mm:ss`。  
`transId`：每次请求前生成；响应不一致未校验。

### 4.7 MachProcParamCollect

| 项目 | 值 |
|---|---|
| 旧方法 | `public MesResponseDataKit MachProcParamCollect(MachProcParCollDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:175-180` |
| URL 字段 | `MesParam.Instance.MachProcParamCollectIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `MachProcParCollDataKit : MesRequestDataKit` |
| 响应实体 | `MesResponseDataKit` |
| fixture | `MesApiFixtures/07_MachProcParamCollect.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求 JSON 层级/字段 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| `oprSequenceNo` | `string` | 是 | 工序号 |
| `serialnoList` | `List<MachProcSerialnoDataKit>` | 是 | 条码集合 |
| `serialnoList[].contaienr` | `string` | 是 | 旧字段拼写错误，保留 `contaienr`；自动和手动路径未赋值 |
| `serialnoList[].serialno` | `string` | 是 | 条码号 |
| `serialnoList[].paramnoList` | `List<MachProcParCollMapDataKit>` | 是 | 参数集合 |
| `serialnoList[].paramnoList[].workStep` | `string` | 是 | 预留字段；不区分时按注释可使用空值或 `NA` |
| `serialnoList[].paramnoList[].location` | `string` | 是 | 通道/腔体/模块号 |
| `serialnoList[].paramnoList[].paramno` | `string` | 是 | 参数编号，保留小写 `no` |
| `serialnoList[].paramnoList[].paramValue` | `string` | 是 | 参数值 |
| `serialnoList[].paramnoList[].parameterResults` | `string` | 是 | 参数结果 |
| `serialnoList[].paramnoList[].collectionTime` | `string` | 是 | `yyyy-MM-dd HH:mm:ss` |
| `serialnoList[].paramnoList[].seq` | `string` | 是 | 次数 |

响应私有字段：无，仅有公共响应字段。

触发位置与条件：

- `MainForm.cs:4420-4461`：仅当 `OutboundDataList.Count > 0` 且 `MachProcDataList.Count > 0`。
- 每个收集到的条码构造一条 `serialnoList` 请求。
- 仅 `OnlineState == true` 时调用 MES。
- 另可由 `MainForm.cs:6664-6700` 手动测试按钮触发。

成功/失败：

- 背景出站流程创建响应变量后未读取，业务失败不影响后续出站。
- 手动测试按钮按响应非 null 且 `resultCode == "0"` 显示结果。

日志：中文接口名 `设备过程参数采集`。  
日期格式：公共 `eventTime` 与 `collectionTime` 均为 `yyyy-MM-dd HH:mm:ss`。  
`transId`：每个条码请求前生成；响应不一致未校验。

### 4.8 ComponentInstallation

| 项目 | 值 |
|---|---|
| 旧方法 | `public CompInstallResponseDataKit ComponentInstallation(ComponentInstallDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:257-263` |
| URL 字段 | `MesParam.Instance.ComponentInstallationIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `ComponentInstallDataKit : MesRequestDataKit` |
| 响应实体 | `CompInstallResponseDataKit : MesResponseDataKit` |
| fixture | `MesApiFixtures/08_ComponentInstallation.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求 JSON 层级/字段 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| `partsNoList` | `List<CompInstallMapDataKit>` | 是 | 零部件信息集合 |
| `partsNoList[].location` | `string` | 是 | 旧调用固定为 `"NA"` |
| `partsNoList[].partsNo` | `string` | 是 | 零部件编码 |
| `partsNoList[].quantity` | `string` | 是 | 旧调用固定为 `"1"` |

响应字段：

| 层级/JSON 字段名 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| 公共响应字段 | 4 个 `string` | 是 | 见 3.5 |
| `partsNoList` | `List<CompInstallResponseMapDataKit>` | 是 | 零部件响应集合 |
| `partsNoList[].partsNo` | `string` | 是 | 零部件编码 |
| `partsNoList[].productno` | `string` | 是 | 物料编码，保留小写 `no` |
| `partsNoList[].productName` | `string` | 是 | 物料描述 |
| `partsNoList[].maxQty` | `string` | 是 | 最大使用次数 |
| `partsNoList[].alertQty` | `string` | 是 | 预警次数 |
| `partsNoList[].usedQty` | `string` | 是 | 已使用次数 |

触发位置与条件：

- `MainForm.cs:4199-4285`：`InstallCodeDataList` 有数据时，每个零部件上机事件发一次请求；仅在线时调用。
- `MainForm.cs:4670-4831`：零部件输入框 `TextChanged` 路径。该路径在 `OnlineState == false` 时也仍会调用 MES；离线失败不会被当作业务失败，这是旧代码的实际异常点。
- `MainForm.cs:5289-5375`：零部件上机按钮路径；仅在线时调用。

成功/失败：

- 成功：响应非 null 且 `resultCode == "0"`。
- 成功后若 `partsNoList` 非空且 `maxQty`、`alertQty`、`usedQty` 非空，则把三项返回 PLC。
- 失败且 `ProductionMode != 3` 时，上机结果为失败；模式 3 不阻断。
- 成功分支直接访问 `mesResponse.partsNoList.Count`，未先检查集合是否为 null；集合为 null 时会抛异常。

日志：中文接口名 `零部件上机`。  
日期格式：设备事件时间或 `DateTime.Now`，均为 `yyyy-MM-dd HH:mm:ss`。  
`transId`：每次请求前生成；响应不一致未校验。

### 4.9 ComponentRemoval

| 项目 | 值 |
|---|---|
| 旧方法 | `public MesResponseDataKit ComponentRemoval(ComponentRemovalDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:265-271` |
| URL 字段 | `MesParam.Instance.ComponentRemovalIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `ComponentRemovalDataKit : MesRequestDataKit` |
| 响应实体 | `MesResponseDataKit` |
| fixture | `MesApiFixtures/09_ComponentRemoval.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求 JSON 层级/字段 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| `partsNoList` | `List<CompRemovalMapDataKit>` | 是 | 零部件信息集合 |
| `partsNoList[].location` | `string` | 是 | 旧调用固定为 `"NA"` |
| `partsNoList[].partsNo` | `string` | 是 | 零部件编码 |
| `partsNoList[].status` | `string` | 是 | `EquipUnloadDataKit.Qty` |

响应私有字段：无，仅有公共响应字段。

触发位置与条件：

- `MainForm.cs:3880-4054`：`EquipUnloadDataList` 中 `DataType == 1`。
- 仅在线且该扫码类型上次在线下机的 `CodeOnlineFlag == true` 时调用。
- 另可由 `MainForm.cs:6161-6186` 手动测试按钮触发。

成功/失败：

- 成功：响应非 null 且 `resultCode == "0"`。
- 失败且 `ProductionMode != 3` 时返回 PLC 失败；模式 3 不阻断。
- 成功时清空对应零部件码和在线标志并保存参数。

日志：中文接口名 `零部件下机`。  
日期格式：`eventTime` 取设备下机事件时间，格式 `yyyy-MM-dd HH:mm:ss`。  
`transId`：每次请求前生成；响应不一致未校验。

### 4.10 ToolingUsage

| 项目 | 值 |
|---|---|
| 旧方法 | `public MesResponseDataKit ToolingUsage(ToolingUsageDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:273-279` |
| URL 字段 | `MesParam.Instance.ToolingUsageIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `ToolingUsageDataKit : MesRequestDataKit` |
| 响应实体 | `MesResponseDataKit` |
| fixture | `MesApiFixtures/10_ToolingUsage.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求 JSON 层级/字段 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| `partsNoList` | `List<ToolingUsageMapDataKit>` | 是 | 零部件信息集合 |
| `partsNoList[].partsNo` | `string` | 是 | 零部件编码 |
| `partsNoList[].useTimes` | `string` | 是 | 使用次数 |

响应私有字段：无，仅有公共响应字段。

触发位置与条件：

- `MainForm.cs:3880-4054`：`EquipUnloadDataList` 中 `DataType == 2`。
- 仅在线时调用；该分支不要求 `CodeOnlineFlag`。
- 另可由 `MainForm.cs:6285-6309` 手动测试按钮触发。

成功/失败：

- 成功：响应非 null 且 `resultCode == "0"`。
- 失败且 `ProductionMode != 3` 时 `unloadResult = false`；模式 3 不阻断。

日志：中文接口名 `零部件使用寿命上传`。  
日期格式：`eventTime` 取使用寿命事件时间，格式 `yyyy-MM-dd HH:mm:ss`。  
`transId`：每次请求前生成；响应不一致未校验。

### 4.11 InboundCheckAndData

| 项目 | 值 |
|---|---|
| 旧方法 | `public InboundResponseDataKit InboundCheckAndData(InboundCheckDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:281-287` |
| URL 字段 | `MesParam.Instance.InboundCheckAndDataIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `InboundCheckDataKit : MesRequestDataKit` |
| 响应实体 | `InboundResponseDataKit : MesResponseDataKit` |
| fixture | `MesApiFixtures/11_InboundCheckAndData.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求 JSON 层级/字段 | C# 类型 | 允许为空 | 旧值/说明 |
|---|---|---|---|
| `cavity` | `string` | 是 | 旧调用赋 `""` |
| `wipOrderNo` | `string` | 是 | `MesParam.WipOrderNo` |
| `oprSequenceNo` | `string` | 是 | `MesParam.OprSequenceNo` |
| `isFirstProcess` | `string` | 是 | 旧调用固定 `"1"` |
| `inSnType` | `string` | 是 | 旧调用固定 `"C1"` |
| `container` | `string` | 是 | 旧调用赋 `""` |
| `serialnoList` | `List<InboundSerialnoDataKit>` | 是 | 条码集合 |
| `serialnoList[].serialno` | `string` | 是 | 条码号 |

响应字段：

| 层级/JSON 字段名 | C# 类型 | 允许为空 | 说明 |
|---|---|---|---|
| 公共响应字段 | 4 个 `string` | 是 | 见 3.5 |
| `serialNoList` | `List<InboundResponseSerialnoDataKit>` | 是 | 条码集合；注意大写 `N` |
| `serialNoList[].serialNo` | `string` | 是 | 条码号 |
| `serialNoList[].istextCell` | `string` | 是 | 是否测试电芯，保留旧拼写 `istextCell` |
| `serialNoList[].isRework` | `string` | 是 | 是否在线返工，`"1"` 代表是 |
| `serialNoList[].productParameter` | `List<ObtainProductParamDataKit>` | 是 | 产品参数 |
| `serialNoList[].equipmentParameter` | `List<ObtainProductParamDataKit>` | 是 | 设备参数 |

`serialNoList[].productParameter[]` 与 `serialNoList[].equipmentParameter[]` 均严格使用 4.2 的 `ObtainProductParamDataKit` 10 个字段，字段名和大小写不得变化。

触发位置与条件：

- `MainForm.cs:4363-4416`：`InboundDataList` 有数据且 `OnlineState == true`。
- 正常在线时每个入站事件发一次请求；成功后返回 PLC 结果。
- 离线且 `OfflineDataUploadFlag == true` 时，把请求 XML 保存到离线目录，不发 MES。
- `MainForm.cs:4582-4622`：MES 恢复在线后由离线上传线程读取 XML，逐个调用 MES。
- 离线重放不检查响应结果，调用后立即删除 XML。
- 另可由 `MainForm.cs:6702-6730` 手动测试按钮触发。

成功/失败：

- 正常在线路径：响应非 null 且 `resultCode == "0"` 为成功。
- 失败且 `ProductionMode != 3` 时返回 PLC 入站失败；模式 3 不阻断。
- 离线重放路径：不读取返回值，也不因失败保留文件。
- 手动测试按钮按 `resultCode` 显示成功或失败。

日志：中文接口名 `条码入站`。  
日期格式：`eventTime = yyyy-MM-dd HH:mm:ss`。  
`transId`：请求构造时生成并存入请求 XML；离线重放沿用原 `transId`，不重新生成；响应不一致未校验。

### 4.12 OutboundCheckAndData

| 项目 | 值 |
|---|---|
| 旧方法 | `public MesResponseDataKit OutboundCheckAndData(OutboundCheckDataKit data)` |
| 方法位置 | `MesMoudle/MesInterface.cs:289-295` |
| URL 字段 | `MesParam.Instance.OutboundCheckAndDataIAddr` |
| HTTP | `POST application/json` |
| 请求实体 | `OutboundCheckDataKit : MesRequestDataKit` |
| 响应实体 | `MesResponseDataKit` |
| fixture | `MesApiFixtures/12_OutboundCheckAndData.json`（`SourceDerived`） |

公共请求字段：8 个全部使用。

| 私有请求 JSON 层级/字段 | C# 类型 | 允许为空 | 旧值/说明 |
|---|---|---|---|
| `wipOrderNo` | `string` | 是 | `MesParam.WipOrderNo` |
| `oprSequenceNo` | `string` | 是 | `MesParam.OprSequenceNo` |
| `isFirstProcess` | `string` | 是 | 旧调用固定 `"1"` |
| `outSnType` | `string` | 是 | 旧调用固定 `"C1"` |
| `oprType` | `string` | 是 | 旧调用赋 `""` |
| `container` | `string` | 是 | 旧调用赋 `""` |
| `serialnoList` | `List<OutboundSerialnoDataKit>` | 是 | 条码集合 |
| `serialnoList[].serialno` | `string` | 是 | 条码号 |
| `serialnoList[].ProductionMode` | `string` | 是 | 生产模式，保留大写 `P` |
| `serialnoList[].inboundDate` | `string` | 是 | 入站时间；部分路径为空字符串 |
| `serialnoList[].outBoundDate` | `string` | 是 | 出站时间，`yyyy-MM-dd HH:mm:ss` |
| `serialnoList[].gear` | `string` | 是 | 档位 |
| `serialnoList[].traceabilityLevel` | `List<OutboundLevelDataKit>` | 是 | 追溯层级 |
| `serialnoList[].traceabilityLevel[].childSerialNo` | `string` | 是 | 子条码 |
| `serialnoList[].traceabilityLevel[].slot` | `string` | 是 | 位置号码 |
| `serialnoList[].ProductConsume` | `List<OutboundProductConsumeDataKit>` | 是 | 物料消耗层级，保留大写 `P` |
| `serialnoList[].ProductConsume[].labelNumber` | `string` | 是 | 标签号 |
| `serialnoList[].ProductConsume[].precisionCode` | `string` | 是 | 精追码 |
| `serialnoList[].ProductConsume[].qty` | `string` | 是 | 消耗数量 |
| `serialnoList[].ProductConsume[].isConsumed` | `string` | 是 | 是否完全消耗 |
| `serialnoList[].reasonList` | `List<OutboundReasonDataKit>` | 是 | 缺陷代码层级 |
| `serialnoList[].reasonList[].reasonCode` | `string` | 是 | 缺陷代码 |
| `serialnoList[].productParam` | `List<OutboundProductParDataKit>` | 是 | 产品工艺参数 |
| `serialnoList[].productParam[].parameterCode` | `string` | 是 | 参数编码 |
| `serialnoList[].productParam[].TextValue` | `string` | 是 | 参数值，保留大写 `T` |
| `serialnoList[].productParam[].parameterResults` | `string` | 是 | 参数结果 |
| `serialnoList[].productParam[].seq` | `string` | 是 | 次数 |

响应私有字段：无，仅有公共响应字段。

触发位置与条件：

- `MainForm.cs:4420-4543`：`OutboundDataList` 有数据；只有 `OnlineState == true` 时调用 MES。
- 在线成功后，若存在 `CodeReplaceUnit`，把 `resultCode == "0"` 转为 PLC 的 `"1"`，否则为 `"2"`。
- 离线时不发 MES；若 `OfflineDataUploadFlag == true`，保存请求 XML。
- `MainForm.cs:4582-4651`：恢复在线后离线上传线程逐条重放；不检查响应，调用后删除 XML。
- 另可由 `MainForm.cs:6617-6661` 手动测试按钮触发。

成功/失败：

- 成功：响应非 null 且 `resultCode == "0"`。
- 在线正常路径若响应为 null 或 `resultCode != "0"`，给代码替换单元返回失败；`ProductionMode == 3` 时旧代码仍直接返回成功。
- 手动测试按钮按响应判断并显示消息。
- 离线重放不根据响应判断成败。

日志：中文接口名 `条码出站`。  
日期格式：`eventTime`、`outBoundDate` 为 `yyyy-MM-dd HH:mm:ss`；`inboundDate` 可能为空或 `yyyy-MM-dd HH:mm:ss`。  
`transId`：请求构造时生成并存入请求 XML；离线重放沿用原 `transId`；响应不一致未校验。

## 5. 明确排除项

| 名称 | 旧源码状态 | 本契约处理 |
|---|---|---|
| `UploadLimitVerify` | `return null` | 不列为真实接口 |
| `UploadNGPicture` | `return null` | 不列为真实接口 |
| RabbitMQ `PublishMessage` | 已注释 | 不作为正式通道 |
| 异步 `Task` 改造 | 未存在 | 不引入 |
| 新字段/重命名字段 | 未存在 | 不补充、不改名 |

## 6. 取证验收清单

- [x] 12 个接口均定位旧方法、URL 字段、HTTP 方式、请求/响应实体。
- [x] 公共字段与接口私有字段均按旧 C# 成员名记录。
- [x] 嵌套数组层级、大小写和旧拼写错误均保留。
- [x] 所有字段按旧实体类型标记可空性。
- [x] 日期格式和 `transId` 规则按实现记录。
- [x] 触发位置、在线/离线条件和失败处理已记录。
- [x] 超时、异常映射、日志内容已记录。
- [x] 12 个 fixture 均标记 `SourceDerived`，没有标记 `Captured`。
- [x] 未捕获接口的响应故意缺失，未编造 MES 返回值。
- [x] 登录 fixture 的账号、密码已脱敏。
