# 旧项目配置清单与完整性快照

> 取证日期：2026-12-05（Asia/Shanghai）  
> 旧项目根目录：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 取证方式：只读。未修改旧项目文件，未连接真实 PLC。  
> 结论范围：本次现场快照的配置事实；不等同于已验证 PLC 在线或生产流程可用。

## 1. 取证基线

- 旧项目共扫描 404 个文件（含隐藏文件）。
- 按前 16 字节检查 OneDLP 文件头 `25 4F 4E 45 44 4C 50 5F 48 45 41 44 45 52 25 00`，命中 0 个文件，因此本次不需要调用统一解密工具。
- 旧源码、XML 和除 `PLCCom.ini` 外的 INI 均为 UTF-8 可解析文本；`PLCCom.ini` 为 GB18030/CP936 编码。
- 配置运行目录由 `DataSet/PublicVar.cs:48,140-148` 确定为 `Application.StartupPath\SysConfig`。本快照对应的启动目录是 `MESAPP\bin\Debug`。
- `EndPort.cs:330-333` 先按 PLC 类型加载 `PLCCom.ini`，再加载 `SysConfig\PLC\{PlcType}\ComUnit_{Port}.dat`。

## 2. 必查文件清单

下表中的路径均相对于旧项目根目录。`SHA-256` 可用于确认后续是否拿到同一份现场快照。

| 项目 | 状态 | 实际路径 | 字节数 | 原文时间 | 编码/格式 | SHA-256 |
|---|---|---:|---:|---|---|---|
| `SysParam.ini` | 存在 | `MESAPP\bin\Debug\SysConfig\SysParam\SysParam.ini` | 254 | 2026-09-22 14:55:54 | UTF-8 | `08B4DA36E0FAC8375042F86AECF8F587A105281EDF257DACF462AF182CE53849` |
| `MesParam.xml` | 存在 | `MESAPP\bin\Debug\SysConfig\MesParam\MesParam.xml` | 7,126 | 2026-09-22 14:19:02 | UTF-8 XML | `287A0F49FF3C3BF8BF65EAB85A366D006651759C28025AA634312BB385A581FD` |
| `ObtainProcessParData.ini` | 存在 | `MESAPP\bin\Debug\SysConfig\MesParam\ObtainProcessParData.ini` | 3,566 | 2026-09-22 11:49:17 | UTF-8 | `CFFAD62085B540458220D18F497AAA61BADC28AA1AE4CD234AF12F1F0DC43D8F` |
| `ServerNet.xml` | 存在 | `MESAPP\bin\Debug\SysConfig\ServerNet.xml` | 202 | 2024-03-19 09:51:32 | UTF-8 XML | `4CA8B6D806A3982CAB94FA6802B68B1E3BFFC0B8976B12267BB491CE8713C14F` |
| `PLCCom.ini` | 存在 | `MESAPP\bin\Debug\SysConfig\PLC\PLCCom.ini` | 429 | 2026-09-15 13:53:58 | GB18030/CP936 | `B87C622A80DE726DA52A17C0C093D98E6ADA64F54389D84A383ED8AD32D65AB0` |
| `ComUnit_Com_Signal.dat` | 存在 | `MESAPP\bin\Debug\SysConfig\PLC\OMRON_EIP\ComUnit_Com_Signal.dat` | 40,749 | 2026-09-15 13:53:58 | BinaryFormatter | `0394601CC4397D17FF785D8E8EE0E6538A8723BE8B589D09275A69A40F7F0B32` |
| `ComUnit_Com_Mes.dat` | 存在 | `MESAPP\bin\Debug\SysConfig\PLC\OMRON_EIP\ComUnit_Com_Mes.dat` | 15,099 | 2026-09-15 13:53:58 | BinaryFormatter | `0F9BF6339F6D2B5FBFCBE12D41D444A4ACFBD1D442357A85F89E44E774DF0858` |
| `UserInfo.ini` | 存在、隐藏 | `MESAPP\bin\Debug\UserInfo.ini` | 118 | 2026-09-22 14:55:56 | UTF-8 | `19858DEAFA74F889EDBC76A8DACA5B2FE719D2951E69513AF14975768339AA7B` |
| 白班统计 XML | 存在 | `MESAPP\bin\Debug\Solution\电芯产量统计\电芯产量统计_白班_Statistics.xml` | 3,601 | 2026-09-22 14:47:30 | UTF-8 XML | `7DB098849F0C4FE1A5C7175FF89B9D4F64CFCF79D6EA2AF4D3AD8F4553A350A6` |
| 夜班统计 XML | 存在 | `MESAPP\bin\Debug\Solution\电芯产量统计\电芯产量统计_夜班_Statistics.xml` | 3,601 | 2026-09-22 14:47:30 | UTF-8 XML | `27D95482E6B9ABB63353CEA020D1889A16CB34424C52902929B0F026E4218151` |
| 总计统计 XML | 存在 | `MESAPP\bin\Debug\Solution\电芯产量统计\电芯产量统计_总计_Statistics.xml` | 3,601 | 2026-09-22 14:47:30 | UTF-8 XML | `AF6DD4750FF39359EF18F8A6ACA31850F79B696214185CDEAE3E64F7461EE4A3` |

未发现上述必查项的缺失副本或多路径歧义。`UserInfo.ini` 带隐藏属性，但可按完整路径只读访问。

## 3. 配置内容快照

### 3.1 `SysParam.ini`

来源：`MESAPP\bin\Debug\SysConfig\SysParam\SysParam.ini:1-12`。

| 配置项 | 值 | 用途/关联 |
|---|---|---|
| `SaveRootPath` | `D:\` | 数据与日志根目录 |
| `IsSaveData` | `True` | 保存设备数据 |
| `IsSaveLog` | `True` | 保存日志 |
| `CycleTime` | `250` | PLC Signal/MES 两个端口的轮询周期基值，单位 ms |
| `Enable_CycleLog` | `True` | 每 10 个轮询周期记录一次平均周期 |
| `MachineNo` | `CY102_01#` | 本地数据文件名使用 |
| `DayShift` | `7:30:00` | 白班开始时间 |
| `NightShift` | `19:30:00` | 夜班开始时间 |
| `Enable_ObtainParam` | `False` | MES 工艺参数下发总门控关闭 |
| `IsDelTempBatteryData` | `False` | 不自动删除临时电芯数据 |
| `Enable_AppendPrefixForDateFolder` | `False` | 日期目录不加前缀 |

`MainForm.cs:74-75` 在启动时加载该文件后立即回写当前字段。代码证据表明 `CycleTime` 被 `EndPort_Signal.cs:55` 和 `EndPort_Mes.cs:59` 用作端口轮询周期。

### 3.2 `MesParam.xml`

来源：`MESAPP\bin\Debug\SysConfig\MesParam\MesParam.xml`，完整内容以表 2 的 SHA-256 固定。

关键值：

- `OnlineState=true`，`OfflineDataUploadFlag=false`。
- `MesServerAddr=https://58.51.36.106:4432`。
- MES API 基址为 `http://172.21.30.92:31587`，包含登录校验、加工信息、设备状态、报警、上料、下料、过程参数、零部件上下机、工装使用、入站和出站等接口。
- RabbitMQ 配置为 `127.0.0.1:5672`，用户名、密码、Exchange 和 Queue 均未填写。
- `FactoryNo=10011`，`LineName=RB2`，`MachineNo=XNY-C3-2F-037`，`WorkShopSection=RB2ZP`，`OprSequenceNo=3050`，`ProductionMode=1`。
- 当前测试工单为 `WipOrderNo=Test_20260206`；`WipOrderNoList` 中有一条值与主工单号不同，不能据此推断当前生产工单。
- 内网地址范围为 `192.168.3.131` 到 `192.168.3.171`；登记的地址包括 `.161/.141/.132/.131`。
- `UploadToolUsageTimeSpan=3600` 秒；`UploadStateTimeSpan=3600` 秒。
- MySQL 为 `localhost:3306/equipdata`，配置文件中存在账号密码，本文不展开凭据。
- `Enable_MysqlBackup=false`。

注意：`SysParam.ini` 的 `MachineNo=CY102_01#` 与 `MesParam.xml` 的 `MachineNo=XNY-C3-2F-037` 不同。源码中本地数据路径取前者，而 `ComUnit_ReadMData.Execute` 在第 114 行把 MES 数据首字段覆盖为后者。这是既有配置差异，迁移时需按业务用途保留，不能擅自合并。

### 3.3 `ObtainProcessParData.ini`

来源：`MESAPP\bin\Debug\SysConfig\MesParam\ObtainProcessParData.ini:1-158`。

- 共 157 个键值项，其中 23 项为非零或 `True`。
- `DataReadFlag=True`。
- 非零容差包括：`AnoCoilTension_Tol=22.5`、`CatCoilTension_Tol=22.5`、`AnoTabHeight_Tol=15`、`CatTabHeight_Tol=17`、`SepaToCatDist_Up_Tol=0.7`，其余非零项为 0.5、0.75、1 等。
- 文件路径和加载逻辑见 `MainForm.cs:5734`、`ManualParamForm.cs:160`。
- 虽然该文件已读取，`SysParam.ini` 的 `Enable_ObtainParam=False` 关闭了参数下发队列调用；相关地址仍保留在 Signal `.dat` 中，但不能视为当前正在下发。

### 3.4 `ServerNet.xml`

来源：`MESAPP\bin\Debug\SysConfig\ServerNet.xml`。

```text
NetIP   = 192.168.3.161
NetPort = 8080
```

`MainForm.cs:170-188` 在启动时加载该文件并尝试启动本地服务器。该配置描述旧程序自身服务器，不是 PLC 远端端口。

### 3.5 `PLCCom.ini`

来源：`MESAPP\bin\Debug\SysConfig\PLC\PLCCom.ini:1-25`，编码为 CP936。

| 节 | 运行时引用 | `PlcType` | 远端 | 本地 | 绑定/探活 |
|---|---|---:|---|---|---|
| `PLCInfo_Com_Signal` | 是，`Com_Signal` | 2 | `192.168.3.100:44818` | `192.168.3.161:8000` | `IsBindLocal=False`；`PingNum=3`；`PingTimeOut=3000` |
| `PLCInfo_Com_Mes` | 是，`Com_Mes` | 2 | `192.168.3.100:44818` | `192.168.3.161:8000` | `IsBindLocal=False`；`PingNum=3`；`PingTimeOut=3000` |
| `通讯测试端口` | 未发现运行时加载引用 | 2 | `192.168.3.100:44818` | `192.168.3.171:8001` | 该节未配置 `IsBindLocal`、`PingNum`、`PingTimeOut` |

`PlcType=2` 对应旧 `PLC.dll` 的 `EPLCType.OMRON_EIP`。远端端口 `44818` 是 EtherNet/IP 标准端口；旧客户端实际创建 TCP 流式 Socket。因两个正式端口均设置 `IsBindLocal=False`，其中 `LocalIP`/`LocalPort` 不参与本地绑定。

### 3.6 `ComUnit_Com_Signal.dat` 与 `ComUnit_Com_Mes.dat`

两个文件均为 `BinaryFormatter` 序列化的 `List<ComUnit>`：

- Signal：30 个实例，全部序列化 `Enable=True`。
- MES：8 个实例，全部序列化 `Enable=True`。
- 两端口合计 38 个实例，覆盖 9 个不同的 `ComUnit` 类。
- 源码共有 11 个 `ComUnit` 子类；`ComUnit_UnloadReport` 和 `ComUnit_CompRemoval` 未出现在任何现场 `.dat` 中。

完整地址、实例顺序、方向和参数见 [PlcConfigurationSnapshot.md](PlcConfigurationSnapshot.md)；协议语义见 [PlcProtocolSnapshot.md](PlcProtocolSnapshot.md)。

### 3.7 `UserInfo.ini`

来源：`MESAPP\bin\Debug\UserInfo.ini`，由 `LoginModule/LoginHelper.cs:18` 定位。

- 存在 `E_Developer`、`E_Administrator`、`E_Engineer`、`E_Operator` 四个角色。
- 四个值均非空，按旧文件形式保存的是加密字符串；本文不复制凭据密文或推算明文。
- 该文件用于旧本地登录，不是 PLC 通讯协议内容。

## 4. Solution 统计 XML

三个统计 XML 的根类型均为 `StatisticsDataKit_Battery`，日期均为 `2026-09-22`，`Details` 为空。白班、夜班、总计文件中的 `Total_All`、C/D/E 工位总计、对齐度、短路、称重等全部统计块均为：

```text
TotalNum=0  NgNum=0  OkNum=0  NgRatio=0  OkRatio=0  Result=true
```

因此这是当日零计数快照，不可当成产量基线，也不能据此证明设备当天未生产。

## 5. 缺失与相关文件

### 5.1 明确缺失

无。任务列出的 8 个重点文件全部存在；Solution 统计 XML 找到 3 个。

### 5.2 未生成的派生文件

- 本次未生成任何现场 JSON 配置。
- 本次未生成或修改 `.dat`。
- 本次未运行旧 `MESAPP.exe`，未连接 `192.168.3.100`，未执行 PLC 或 MES 业务。

## 6. 一致性风险

1. `PLCCom.ini` 的 `通讯测试端口` 是文件中的有效节，但未找到正式程序加载该节的源码；不能把它列为生产运行端口。
2. 两个正式端口指向同一 PLC 和同一远端端口，并在启动时建立两条独立连接；跨端口的全局轮询先后顺序不确定。
3. `LimitVerify` 实例虽然 `Enable=True`，但两个触发地址为空，现场没有有效入口触发其权限校验逻辑。
4. `ObtainProcPar` 实例虽然 `Enable=True`，但 `SysParam.Enable_ObtainParam=False` 关闭了唯一调用入口。
5. 两个工单扫码实例只配置了扫码触发、结果和条码反馈地址；其下料相关地址为空，不应列入当前有效地址。
6. `ComUnit_UnloadReport`、`ComUnit_CompRemoval` 只有源码定义，没有现场配置实例。

## 7. 结论

现场快照的静态配置已完整取得并可追溯，但本次没有验证网络可达性、PLC 在线状态或业务闭环。后续实现必须以 9 个已配置类为集合，同时保留上述空入口和总门控，不能把 11 个源码类全部视为现场启用能力。
