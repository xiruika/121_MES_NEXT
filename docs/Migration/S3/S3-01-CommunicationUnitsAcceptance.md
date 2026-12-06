# S3-01 第一批通讯单元迁移验收报告

> 验收日期：2026-12-05（Asia/Shanghai）  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 新项目：`E:\代码\CSharpProjects\121MES.Next`  
> 范围：`ComUnit_HeartBeat`、`ComUnit_AcqSignal`、`ComUnit_ScanSignal`

## 1. 结论

本批三个通讯单元已完成代码级迁移和模拟 PLC 验收。

- 自动测试：通过 `187` 项，失败 `0` 项，跳过 `0` 项。
- 本批专项测试和 PLC 端口回归：通过 `64` 项。
- 未连接真实 PLC，现场协议 I/O 仍需联调。
- 未修改、未重新推断任何生产 PLC 地址；单元接收旧 `PLC.AddrInfo` 并原样传给
  `PLC.dll`。

验收状态：

| 项目 | 状态 |
| --- | --- |
| 旧源码逐项迁移 | 通过 |
| PLC 地址字段保留 | 通过 |
| 触发、复位和握手顺序 | 通过 |
| 写回结果码 | 通过 |
| 模拟 PLC 场景 | 通过 |
| `.NET 10` 构建与全量回归 | 通过 |
| 真实 PLC 现场读写 | 未执行，待现场验收 |

## 2. 代码落点

| 单元 | 新实现 |
| --- | --- |
| `ComUnit_HeartBeat` | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/ComUnit_HeartBeat.cs` |
| `ComUnit_AcqSignal` | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/ComUnit_AcqSignal.cs` |
| `ComUnit_ScanSignal` | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/ComUnit_ScanSignal.cs` |
| 旧枚举数值 | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/EScanType.cs` |
| 事件载荷 | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/CommunicationUnitSignals.cs` |

`IPlcClient` 增加透传读写：

- `ReadAsync(AddrInfo, CancellationToken)`
- `WriteAsync(AddrInfo, string, CancellationToken)`

`LegacyPlcClient` 仍调用旧 `BaseCom.Read/Write`。地址对象不在适配层转换，也不按
字符串重新拼装，因此保留了旧 `AddrInfo` 的 `LabelList`、地址类型和复合读取能力。

## 3. 保留项对照

### 3.1 HeartBeat

| 项目 | 旧行为 | 新实现 |
| --- | --- | --- |
| 地址 | `Address_Send` | 同名 `AddrInfo?` 属性 |
| 默认周期 | `250 ms` | `250 ms` |
| 触发条件 | 间隔严格 `> CycleTime` | 严格 `>` |
| 写入值 | `"1"` | `"1"` |
| 时间更新 | 写入前更新时间 | 写入前更新时间 |
| 未到周期 | 返回 `true` | 返回 `true` |

### 3.2 AcqSignal

保留全部地址字段：

- `Address_Acq`
- `Address_Result`
- `Address_Data`

保留配置和结果行为：

- 只接受读取结果首元素为 `int` 且值等于 `1`。
- `IsReset=true` 时，先向 `Address_Acq` 写 `"0"`，再派发
  `DeviceID + OrderID` 事件。
- 复位写失败时仍派发事件，最终执行结果为失败。
- 正常响应先写 `Address_Data`，再写 `Address_Result`。
- 数据写失败时结果码改为 `"2"`。
- `DataLength != -1` 且长度不符时，先写数据，再把结果地址写作 `"2"`；仍保留旧
  实现的返回布尔值语义。
- `DataProcessMode` 按旧逗号下标和排序规则处理数据。
- 无防呆，重复触发每次都复位并派发。

### 3.3 ScanSignal

保留全部地址字段：

- `Address_Acq`
- `Address_Unload`
- `Address_UnloadCode`
- `Address_UnloadQty`
- `Address_Result`
- `Address_Data`
- `Address_Qty`
- `Address_UnloadResult`

保留配置字段：

- `IsReset`
- `FoolProofTime`
- `DeviceID`
- `ScanType`
- `CodeLength`
- `IsSendResult`
- `IsSendData`
- `IsSendQty`
- `IsSendUnloadResult`

扫码触发顺序：

1. 读 `Address_Acq`，只接受 `int == 1`。
2. `IsReset=true` 时先写 `"0"`。
3. 复位后检查严格 `> FoolProofTime` 的防呆门限。
4. 门限通过时派发 `ScanSignalData`。

重复触发时，物理复位仍执行；防呆只抑制业务事件，不抑制复位。

下料触发顺序：

1. 读 `Address_Unload`，只接受 `int == 1`。
2. 先写 `"0"`。
3. 依次读 `Address_UnloadCode`、`Address_UnloadQty`。
4. 两个读取都成功且数组非空时派发下料事件。
5. 余量使用旧公式 `PLC整数 / 100.0` 转为字符串。
6. 事件 `DataType=0`。

写回顺序：

- 有数据：`Address_Data` → `Address_Qty` → `Address_Result`。
- 任一步失败即停止后续结果写。
- `data == null`：走 `Address_UnloadResult` 分支。
- `CodeLength` 保留配置值，但不用于 `ComUnit_ScanSignal` 的触发或写回校验，与旧实现一致。

### 3.4 原始结果码

| 值 | 本批语义 | 证据 |
| --- | --- | --- |
| `"1"` | 成功/允许写业务数据 | Acq、Scan 写回测试 |
| `"2"` | 失败/NG，或 Acq 数据长度不符 | Acq、Scan 写回测试 |
| `"0"` | 触发信号复位值 | Acq、Scan 触发测试 |

本批没有把 PLC 复位值 `"0"` 与 MES 成功码混用。

## 4. 轮询和执行顺序

继续以 `PlcPort` 为唯一端口级串行边界：

1. 检查连接，断线时不执行单元。
2. 按通讯单元注册顺序执行全部启用单元。
3. 所有单元执行完成后，再按 FIFO 处理写队列。
4. 同一端口内不会把 `Write` 插到本轮单元执行之前。

专项测试使用 `[HeartBeat, AcqSignal, ScanSignal]` 注册顺序，观测到：

```text
write:heartbeat=1
read:acq.trigger
read:scan.trigger
```

### 4.1 客户端所有权

- 每个 `PlcConnectionService` 在初始化时通过工厂创建一次 `IPlcClient`，字段为只读。
- `PlcConnectionService.Client` 仅供同程序集的 `PlcPort` 获取该唯一实例。
- `PlcPortManager.RegisterPort` 使用
  `Func<IPlcClient, IEnumerable<IPlcCommunicationUnit>>` 创建通讯单元，工厂参数与
  连接服务实际使用对象为同一实例。
- 不同 `PlcPort` 分别创建不同的客户端。
- Connect、自动重连、普通 Disconnect、启动失败回滚和 Manager Stop 均复用该对象。
- 只有 `PlcConnectionService.DisposeAsync` 最终解除事件订阅并 Dispose 客户端，
  且重复调用不会重复释放。
- 心跳通过注册助手按 `IsEnabled` 决定是否加入端口；禁用时不会创建或注册心跳单元，
  启用时直接使用所属端口客户端，不连接新的 PLC 客户端。

## 5. 模拟 PLC 测试

测试替身 `LegacyPlcSimulator` 保存地址读数、模拟读写失败、PLC 断线和完整操作
序列。地址标签均为测试标签，不包含或替代生产 PLC 地址。

| 验收场景 | 覆盖内容 | 结果 |
| --- | --- | --- |
| 信号正常触发 | HeartBeat、Acq、Scan 正常读取和事件 | 通过 |
| 信号复位 | 复位值 `"0"`，禁用复位不写 | 通过 |
| 数据读取失败 | Acq 触发读失败、Scan 下料条码读失败 | 通过 |
| PLC 断线 | 端口不执行任何通讯单元读写 | 通过 |
| 通讯单元禁用 | `Execute`、`Write` 均不访问 PLC | 通过 |
| 重复触发 | Acq 不去重；Scan 复位仍执行、事件受 5000 ms 防呆抑制 | 通过 |
| 数据类型判断 | `int` 触发有效，字符串 `"1"` 无效 | 通过 |
| 多地址读取 | Scan 先读下料条码，再读余量，并缩放 `/100.0` | 通过 |
| 写回顺序 | Acq、Scan 的业务数据和结果地址顺序 | 通过 |
| 原始结果码 | `"1"`、`"2"`、`"0"` 分支 | 通过 |
| 地址完整性 | Acq 3 个、HeartBeat 1 个、Scan 8 个旧地址槽 | 通过 |
| 枚举兼容 | `EScanType` 27 个数值 | 通过 |

## 6. 自动验证

构建和测试命令：

```text
dotnet test .\121MES.Next.sln --nologo --no-restore
```

结果：

```text
通过: 187
失败: 0
跳过: 0
总计: 187
```

本批专项筛选结果：

```text
通过: 64
失败: 0
跳过: 0
总计: 64
```

## 7. 未覆盖边界

以下项目不能由模拟 PLC 代替：

1. 真实 OMRON EIP 标签解析、字节布局和数组长度。
2. 现场 PLC 程序的触发、复位和结果消费时序。
3. 真实断线、TwinCAT/ADS 依赖、重连和超时组合。
4. 现场 `ComUnit_*.dat` 到新运行配置的加载/绑定流程。
5. PLC 工程中符号名到物理变量的映射。

这些项目保持“待现场联调”，不得据本报告标记为真实生产协议已验收。
