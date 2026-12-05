# 旧配置分类与迁移映射（S0-04）

> 取证日期：2026-12-05  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 取证方式：只读。未修改旧配置，未连接 MES/PLC/MySQL/RabbitMQ。  
> 本文件只定义迁移分类和映射要求，不实现配置服务。

## 1. 核心结论

`MesParam.xml` 是数据传输对象直接序列化的结果，同时包含：

- 正式业务配置；
- 运行时状态；
- 条件启用功能；
- 展示字段；
- 已废弃字段；
- 没有运行路径的死配置；
- 明文或弱加密凭据。

因此 `MesParam.xml` **不能整体复制、整体反序列化后保存为新配置，也不能把 XML 根对象直接当业务设置模型**。迁移必须逐字段白名单映射。

另外两点必须明确：

1. `Mysqlinfo` 和 MySQL 备份字段存在，不等于 MySQL 客户端功能有效。当前 `MysqlClient` 初始化代码已注释，依赖它的用户/错误/产品查询界面不可达；只有条件启用的 mysqldump 备份代码仍直接使用 `Mysqlinfo`。
2. RabbitMQ 字段存在，不等于 RabbitMQ 是有效通信通道。RabbitMQ 初始化与发布代码均为注释，正式 MES 通信为 HTTP。

## 2. 分类定义

| 分类 | 定义 | 迁移处理 |
|---|---|---|
| 真正的业务配置 | 直接控制生产行为、通信、路径、身份、阈值或启停 | 白名单解析，人工确认后映射 |
| 运行时状态 | 当前连接状态、操作员、设备状态、临时条码、队列、时间戳 | 不当作配置；必要时先排空/交接 |
| 已废弃配置 | 曾经有实现或 UI，现已被替代 | 不自动迁移，记录迁移来源 |
| 死代码配置 | 当前快照没有可达运行消费者 | 默认丢弃，除非确认新需求 |
| 待确认配置 | 有部分代码但功能不完整、当前关闭或用途不明 | 迁移前由业务/运维确认 |
| 安全凭据 | 密码、弱加密口令、含凭据的连接串 | 单独安全迁移，禁止写入普通报告或日志 |

## 3. 配置文件总表

| 文件 | 当前状态 | 主分类 | 迁移结论 |
|---|---|---|---|
| `SysConfig\SysParam\SysParam.ini` | 存在 | 业务配置 + 路径/运行策略 | 逐字段映射 |
| `SysConfig\MesParam\MesParam.xml` | 存在 | 混合配置 | 必须拆分，禁止整体迁移 |
| `SysConfig\MesParam\ObtainProcessParData.ini` | 存在 | 业务阈值配置 | 保留但受 `Enable_ObtainParam` 门控 |
| `SysConfig\ServerNet.xml` | 存在 | 业务网络配置 | 确认新服务不再使用旧 SocketServer 后可废弃 |
| `SysConfig\PLC\PLCCom.ini` | 存在，CP936 | 通信业务配置 | 由 PLC 迁移流程处理 |
| `SysConfig\PLC\OMRON_EIP\ComUnit_*.dat` | 存在，BinaryFormatter | 通信业务配置 | 仅用一次性转换器迁移，见既有转换设计 |
| `MESAPP\bin\Debug\UserInfo.ini` | 存在、隐藏 | 安全凭据 | 单独处理旧 DES，普通配置迁移不得读取明文 |
| `Solution\电芯产量统计\*_Statistics.xml` | 存在 | 历史统计状态 | 作为历史数据归档，不作为新业务配置 |

配置目录来源：

```text
Application.StartupPath\SysConfig
```

证据：`DataSet/PublicVar.cs:48,140-148`。

## 4. `SysParam.ini`

来源：

```text
MESAPP\bin\Debug\SysConfig\SysParam\SysParam.ini
```

加载代码：`MESAPP/MainForm.cs:74-75`。

| 字段 | 当前快照 | 分类 | 旧用途/迁移动作 |
|---|---|---|---|
| `SaveRootPath` | `D:\` | 业务配置 | 决定数据根；迁移到新存储根配置 |
| `IsSaveData` | `True` | 业务配置 | 是否保存设备数据 |
| `IsSaveLog` | `True` | 业务配置 | 是否保存系统日志 |
| `CycleTime` | `250` | 业务配置 | Signal/MES 端口轮询周期，单位 ms |
| `Enable_CycleLog` | `True` | 业务配置 | 是否记录每 10 次轮询平均周期 |
| `MachineNo` | `CY102_01#` | 业务/命名空间配置 | 只用于本地目录和文件名前缀，不等同 MES 协议设备编号 |
| `DayShift` | `7:30:00` | 业务配置 | 白班开始 |
| `NightShift` | `19:30:00` | 业务配置 | 夜班开始 |
| `Enable_ObtainParam` | `False` | 业务门控 | 关闭工艺参数下发入口，不能因存在地址就视为启用 |
| `IsDelTempBatteryData` | `False` | 业务配置 | 正式数据处理后是否删除临时 CSV |
| `Enable_AppendPrefixForDateFolder` | `False` | 兼容配置 | 开关两种日期目录命名 |

迁移要求：

- `MachineNo` 必须与 `MesParam.MachineNo` 分字段保存。
- `CycleTime`、班次和保存开关不能被写死为当前值。
- `Enable_ObtainParam=False` 必须保留为功能关闭状态，除非业务明确批准改变。
- `Enable_AppendPrefixForDateFolder` 用于读取历史目录，不应简单丢弃。

## 5. `MesParam.xml` 分类

加载位置：

```text
SysConfig\MesParam\MesParam.xml
```

证据：

- `MesMoudle/MesParam.cs:29-36,59-185`
- XML 为 `XmlSerializer` 默认 public 字段持久化。

### 5.1 正式业务配置

#### MES 接口地址

| 字段 | 分类 | 用途 |
|---|---|---|
| `UserLoginVerifyIAddr` | 业务配置 | 登录验证 |
| `ObtainProcessingInfoIAddr` | 业务配置 | 获取参数与工单 |
| `MachStatusReportIAddr` | 业务配置 | 设备状态上报 |
| `MachAlarmReportIAddr` | 业务配置 | 设备报警上报 |
| `FeedingReportIAddr` | 业务配置 | 上料 |
| `UnloadReportIAddr` | 业务配置 | 下料 |
| `MachProcParamCollectIAddr` | 业务配置 | 过程参数采集 |
| `ComponentInstallationIAddr` | 业务配置 | 零部件上机 |
| `ComponentRemovalIAddr` | 业务配置 | 零部件下机 |
| `ToolingUsageIAddr` | 业务配置 | 工装寿命 |
| `InboundCheckAndDataIAddr` | 业务配置 | 入站 |
| `OutboundCheckAndDataIAddr` | 业务配置 | 出站 |

这 12 个字段均被 `MesInterface.cs` 直接读取，接口语义见 [MesApiContract.md](MesApiContract.md)。

#### MES 身份与生产上下文

| 字段 | 分类 | 用途 |
|---|---|---|
| `FactoryNo` | 业务配置 | 报文工厂编号 |
| `WorkShopSection` | 业务配置 | 工段 |
| `LineName` | 业务配置 | 产线 |
| `MachineNo` | 业务配置 | MES 报文设备编号 |
| `OprSequenceNo` | 业务选择状态 | 当前工序；可来自 MES 下发或界面选择 |
| `WipOrderNo` | 业务选择状态 | 当前工单；来自 MES/界面 |
| `WipOrderNoList` | 运行时缓存 | MES 下发工单集合，不应当作人工业务配置 |
| `ProductionMode` | 业务配置 | 1 在线、2 离线、3 防错/强制模式 |

当前快照中 `FactoryNo`、`LineName`、`MachineNo`、`WorkShopSection` 和 `ProductionMode` 非空，并参与请求构造。

#### 模式与周期

| 字段 | 分类 | 用途 |
|---|---|---|
| `OnlineState` | 运行时业务开关 | 当前是否走 MES HTTP |
| `OfflineDataUploadFlag` | 业务门控 | 离线时是否落盘、恢复后上传 |
| `UploadStateTimeSpan` | 业务配置 | 设备状态周期上报间隔，秒 |
| `UploadToolUsageTimeSpan` | 业务配置 | 工装寿命读取/上报间隔，秒 |

`UploadToolUsageTimeSpan` 在 `ComUnit_CompInstall.cs:391-395` 实际使用。当前 XML 中两项周期均为 3600 秒。

#### 内网共享与参数文件

| 字段 | 分类 | 用途 |
|---|---|---|
| `StartIP` / `EndIP` | 业务配置 | 内网共享主机扫描范围 |
| `IntranetInfoDataList` | 业务配置 | 已确认可访问的 IP/计算机名 |
| `ShareFolderName` | 业务配置 | 共享目录名；用于 NG 图片目录和 `ObtainProcessParData.ini` |
| `NGFolderName` | 待确认 | 只用于 NG 图片共享子目录 |

#### NG 映射

| 字段 | 分类 | 迁移要求 |
|---|---|---|
| `BatteryNGTypeList` | 业务配置 | 保留 `id -> NGCode/NGInfo` 映射 |

XML 实际元素名不是字段注释中的 `id/NGCode/NGInfo`，而是：

```xml
<BatteryNGTypeList>
  <ValueTupleOfInt32StringString>
    <Item1>...</Item1>
    <Item2>...</Item2>
    <Item3>...</Item3>
  </ValueTupleOfInt32StringString>
</BatteryNGTypeList>
```

新配置必须显式映射为有命名字段的结构，但迁移源读取要兼容 `Item1/Item2/Item3`。

### 5.2 运行时状态

| 字段族 | 分类 | 说明 |
|---|---|---|
| `OperateName` | 运行时状态 | 当前登录操作员，不是固定配置 |
| `EquipState` | 运行时状态 | 当前设备状态 |
| `CodeReplaceDataList` | 运行时队列 | 待处理电芯换码任务；切流前应排查/排空 |
| `CodeReplaceLock` | 运行时对象 | 仅用于锁定，没有迁移语义 |
| `ToolingUsageDict` | 运行时状态 | `[XmlIgnore]`，启动时按各切割条码是否存在重建 |
| 各类材料/极片/胶带条码字段 | 运行时状态 | 当前在线工装/物料条码 |
| 对应 `*CodeOnlineFlag` | 运行时状态 | 上次上料/上机是否在线 |

材料/工装条码字段族包括：

```text
AnoCoilCode, AnoCoil2Code, AnoOrderCode
CatCoilCode, CatCoil2Code, CatOrderCode
C_SepaCode/D_SepaCode/E_SepaCode
C_Sepa2Code/D_Sepa2Code/E_Sepa2Code
C_TapeCode/D_TapeCode/E_TapeCode
C_Tape2Code/D_Tape2Code/E_Tape2Code
AnoTabCutCode/AnoElecCutCode/CatTabCutCode/CatElecCutCode
C_SepaCutCode/D_SepaCutCode/E_SepaCutCode/CodeTapeCutCode
```

迁移规则：

- 不作为默认业务配置注入新系统。
- 如果切流时字段非空，先形成现场交接清单。
- 不得仅复制条码而遗漏对应 OnlineFlag。
- `ToolingUsageDict` 不得写进新配置；它应由业务规则重建。
- `CodeReplaceLock` 不迁移。

### 5.3 待确认或未闭合功能

#### NG 图片上传

| 字段 | 分类 | 现状 |
|---|---|---|
| `UploadNGPictrue` | 待确认 | 当前 `false` |
| `UploadNGPictruePath` | 待确认 | 上传目标路径 |
| `NGFolderName` | 待确认 | 共享源目录 |

原因：

- 图片扫描线程存在。
- `MesInterface.UploadNGPicture` 是 `return null` 空实现。
- 调用侧只有返回成功才删除源文件，而删除语句本身为 `File.Delete()`，没有传入文件路径，属于未闭合代码。
- 当前配置为关闭状态。

结论：不得把“上传 NG 图片至 MES”当作已验证有效功能迁移。

#### MySQL

| 字段族 | 分类 | 证据/结论 |
|---|---|---|
| `Mysqlinfo` | 条件有效/安全凭据 | 仅条件启用的 mysqldump 备份直接使用 |
| `MysqldumpPath` | 条件有效 | 备份可执行路径 |
| `MysqlBackupPath` | 条件有效 | 备份目录 |
| `MysqlBackupName` | 条件有效 | 备份文件名前缀 |
| `Enable_MysqlBackup` | 条件有效 | 当前 `false` |
| `LastBackupTime` | 运行时状态 | 上次成功备份时间 |
| `MysqlRootPath` | 死代码配置 | 仅配置界面读写 |
| `MysqlPath` | 死代码配置 | 仅配置界面读写 |

关键源码：

- `MainForm.cs:200-201` 创建和连接 `MysqlClient` 的代码被注释。
- `MainForm.cs:921-950,2719-2726,2773-2794` 等交互式数据库功能依赖 `MysqlClient`，当前不可达。
- `MainForm.cs:981-1015,3261-3328` 备份任务是独立静态路径，条件使用 `Mysqlinfo`。

`MesParam.xml` 对 `Mysqlinfo.Server/Port/User/Password/Database` 使用普通 XML 元素保存，没有 MesParam 层加密。凭据值不得复制到迁移报告或普通日志。

当前快照：

- `Enable_MysqlBackup=false`
- `MysqldumpPath` 为空

所以：

- 不能因为 `Mysqlinfo` 存在就迁移在线用户管理、错误码管理或产品查询数据库功能。
- 若要保留月度备份，只迁移备份所需字段，并单独保管账号密码。
- 若不保留备份，`Mysqlinfo` 与所有 MySQL 字段均不进入新业务配置。

### 5.4 已废弃/死配置

| 字段 | 分类 | 原因 |
|---|---|---|
| `MesServerAddr` | 死代码配置 | 仅在配置界面读写，12 个 HTTP 方法不使用 |
| `MqAddress` | 已废弃 | RabbitMQ 初始化注释 |
| `MqPort` | 已废弃 | RabbitMQ 初始化注释 |
| `MqUserID` | 已废弃/敏感 | 仅有配置 UI，无发布通道 |
| `MqPassword` | 已废弃/敏感 | 仅有配置 UI，无发布通道 |
| `ExchangeName` | 已废弃 | RabbitMQ 初始化注释 |
| `MqQueueName` | 已废弃 | RabbitMQ 初始化注释 |

证据：

- `MesInterface.cs:20-30` RabbitMQ 字段和初始化已注释。
- `MesInterface.cs:182-254` 过程参数采集的 RabbitMQ 版本已整体注释。
- `MainForm.cs` 12 个正式接口调用均走 `MesInterface.HttpPost`。

即使配置界面仍显示 RabbitMQ 输入框，也不能据此认定它是有效通信通道。

## 6. `UserInfo.ini` 特殊映射

文件：

```text
MESAPP\bin\Debug\UserInfo.ini
```

格式：

```ini
[UserInfo]
E_Developer=<DES-Base64>
E_Administrator=<DES-Base64>
E_Engineer=<DES-Base64>
E_Operator=<DES-Base64>
```

本报告不复制密文值，更不输出任何旧密码明文。

### 6.1 旧加密实现

源码：

- `LoginModule/LoginHelper.cs:40-46,173-226`
- `Enity/CryptoHelper.cs:11-96`

特征：

- 算法：`DESCryptoServiceProvider`。
- 字符集：GB2312。
- 输出：Base64。
- 使用固定、硬编码的 8 字节 ASCII Key 和 IV。
- 采用 .NET DES 默认 CBC/PKCS7 行为。

固定 Key/IV 值不在本报告中复述，应按泄露密钥处理，不能作为新系统加密方案。

### 6.2 混合格式兼容风险

`LoadUserInfo` 先加载硬编码默认口令；若 INI 中的值与之相同，则保留为明文，否则按 DES 解密。`SaveUserInfo` 则总是加密并设置文件 Hidden。

因此历史 `UserInfo.ini` 可能包含：

- DES Base64 值；
- 与旧默认值相同的明文值。

不得假定每个值都能直接 Base64/DES 解密。

旧源码内还存在硬编码默认口令。其值不在本报告中复制；这些默认口令必须视为已泄露，迁移时应强制更换，不能继续作为新系统默认凭据。

### 6.3 迁移要求

- 单独进入凭据迁移流程，不进入普通配置 JSON。
- 解密只允许在内存和受控一次性流程中发生。
- 不写日志、不进 Git、不出现在文档或错误消息。
- 建议优先重设口令并迁移到现代密码哈希/Secret Store，而不是保留 DES。
- 迁移完成前不得删除原 `UserInfo.ini`。

## 7. `ObtainProcessParData.ini`

来源：

```text
SysConfig\MesParam\ObtainProcessParData.ini
```

分类：业务阈值配置。

- 共 157 个键。
- 包含 Std/Tol/Max/Min 等产品与设备参数。
- `DataReadFlag` 表示参数是否已读取。
- `SysParam.Enable_ObtainParam=False` 关闭 MES 参数下发入口。

迁移规则：

- 保留键名与数值语义。
- 不因门控关闭而删除文件。
- 不在未确认业务批准前把门控改为开启。

## 8. 通信配置

### 8.1 `ServerNet.xml`

分类：旧本地 SocketServer 网络配置。

当前程序仍加载并尝试启动，但新 MES 插件是否继续使用该服务器必须单独确认。没有确认前不能把 IP/端口写入新业务配置。

### 8.2 `PLCCom.ini`

分类：通信业务配置。

- CP936 编码。
- 含 `Com_Signal`、`Com_Mes` 和未加载的“通讯测试端口”。
- 正式转换由 PLC 配置迁移处理。

### 8.3 `ComUnit_*.dat`

分类：通信业务配置。

- BinaryFormatter 私有格式。
- 只能通过固定哈希、固定程序集的一次性转换器迁移。
- 不在本任务内生成或改写。

详见 [BinaryFormatterConversionPlan.md](BinaryFormatterConversionPlan.md)、[PlcConfigurationSnapshot.md](PlcConfigurationSnapshot.md)。

## 9. `MesParam.xml` 迁移算法要求

1. 以只读方式解析 XML。
2. 使用显式字段白名单，不调用旧 `MesParam.LoadXml` 后整体保存。
3. 对每个字段生成“来源、目标、分类、是否迁移、原因”。
4. 将 12 个 URL 映射到新 endpoint 配置。
5. 将 `PublicVar.MachineNo` 和 `MesParam.MachineNo` 保存为两个独立字段。
6. 不迁移 RabbitMQ、`MesServerAddr`、`MysqlRootPath`、`MysqlPath`。
7. MySQL 备份和 NG 图片功能默认关闭，等待业务确认。
8. `BatteryNGTypeList` 完成 `Item1/2/3` 名称映射。
9. 运行时状态不进入默认配置；非空状态先生成交接清单。
10. 凭据进入独立安全流程。
11. 未知 XML 字段不能静默丢弃；记录在未映射报告中。
12. 当前配置值只用于基线，不作为新系统硬编码默认值。

## 10. 当前快照中的非敏感状态

| 项目 | 当前值/状态 |
|---|---|
| 保存日志 | 开启 |
| 保存设备数据 | 开启 |
| MES 在线状态 | 开启 |
| 离线上传开关 | 关闭 |
| 周期日志 | 开启 |
| 日期目录前缀 | 关闭 |
| 获取 MES 参数门控 | 关闭 |
| MES 生产模式 | 在线模式 1 |
| 设备状态上报周期 | 3600 秒 |
| 工装寿命周期 | 3600 秒 |
| 删除临时电芯数据 | 关闭 |
| MySQL 备份 | 关闭 |
| NG 图片上传 | 关闭 |
| RabbitMQ | 无活动运行路径 |

当前快照只代表 2026-09-22 的旧调试配置状态，不代表所有现场版本。

## 11. 验收清单

- [x] 已区分业务配置、运行时状态、已废弃、死代码和待确认配置。
- [x] 已明确 `MesParam.xml` 不能整体迁移。
- [x] 已证明 MySQL 字段存在不等于 MySQL 客户端可达。
- [x] 已证明 RabbitMQ 不是当前正式通信通道。
- [x] 已将 MySQL 备份与 MySQL 交互功能分开判断。
- [x] 已单独记录 `UserInfo.ini` 的旧 DES 方式。
- [x] 报告未输出任何旧密码明文。
- [x] 未修改旧配置，未删除任何文件。
- [x] 未开发配置迁移服务或业务数据服务。
