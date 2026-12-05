# 旧 PLC 通讯协议语义快照

> 取证日期：2026-12-05（Asia/Shanghai）  
> 目标：从旧源码、INI/XML/二进制配置以及随项目交付的 `PLC.dll` 静态证据还原协议行为。  
> 边界：未连接真实 PLC，未向设备写入任何值；所有“执行”描述均指旧代码的正常路径，不代表本机实测。

## 1. 总体结论

- PLC 类型为 OMRON EtherNet/IP：`PlcType=2`，远端 `192.168.3.100:44818`。
- Signal 和 MES 是两个独立 `EndPort`，各有独立监控线程和通讯单元列表。
- 两个线程都使用 `SysParam.CycleTime=250 ms` 作为目标轮询周期。
- 每轮先按配置列表顺序执行所有 `ComUnit.Execute()`，再按 FIFO 顺序清空响应写队列。
- 端口内顺序固定；两端口之间的读取先后不确定。
- 触发值统一使用整数 `1`；普通复位值为 `0`，只有 `ComUnit_ReadMData` 的触发复位值是 `2`。
- 回写结果主要使用 `1=成功`、`2=失败/NG`、`3=扫码流程超时或账号长度无效`。
- 现场配置存在若干“已配置但实际不可达”或“配置与源码不一致”的情况，详见第 9 节。

## 2. 轮询、周期与探活

| 项目 | 现场/源码值 | 行为 | 证据 |
|---|---:|---|---|
| PLC 轮询周期 | 250 ms | 每轮记录耗时；不足 250 ms 时睡眠补齐；超时不补跑，因此实际周期 `>=250 ms` | `SysParam.ini:5`；`PublicVar.cs:93-94`；`EndPort_Signal.cs:200-208`；`EndPort_Mes.cs:200-208` |
| 心跳配置周期 | 250 ms | 距上次写超过 250 ms 才向心跳地址写 `1`，使用严格 `>` | `ComUnit_HeartBeat.cs:35-54` |
| 重连检查间隔 | 200 ms | 断线状态下距上次失败超过 200 ms 才尝试 `Reconnect()`；主循环本身每 250 ms 一轮 | `EndPort_Signal.cs:30-32,97-120`；`EndPort_Mes.cs:34-36,101-124` |
| PLC ping | 最多 3 次，每次 3000 ms | 初始连接和每次重连先做最多 3 次 ping；任一成功才尝试 TCP 连接 | `PLCCom.ini:7-9,22-24`；`PLC.dll` 的 `OMRON_EIP.Connect` IL |
| 扫码防呆 | 5000 ms | `ComUnit_ScanSignal` 与 `ComUnit_CompInstall` 使用严格 `>` 抑制重复业务事件 | `.dat` 中全部相关实例；`ComUnit_ScanSignal.cs:89-95,205-225`；`ComUnit_CompInstall.cs:132-138,277-297` |
| 扫码流程超时 | 30 s | 有效扫码信号进入 MES 后，30 秒仍未完成则向 PLC 写结果 `3` | `MainForm.cs:482,516-540` |
| 工装使用上报周期 | 3600 s | `ComUnit_CompInstall` 对开启工装跟踪的类型按小时读取使用次数并清零 | `MesParam.xml` 的 `UploadToolUsageTimeSpan`；`ComUnit_CompInstall.cs:391-427` |

心跳的 250 ms 是代码的发送门限，不是独立的硬件定时器。它在 250 ms 轮询中被检查，且判断条件是 `>`，所以不能保证本机发送间隔严格等于 250 ms。

## 3. 主循环与执行顺序

### 3.1 启动

`MainForm.Initialize_Com`（`MainForm.cs:284-320`）依次：

1. 创建 Signal 端口并加载 `ComUnit_Com_Signal.dat`。
2. 创建 MES 端口并加载 `ComUnit_Com_Mes.dat`。
3. 依次调用两个端口的 `Connect()`。
4. 注册 PLC 到业务层的事件处理器。

两个端口连接后各启动一个后台监控线程。业务流程的全局先后不能用一个固定序列表示。

### 3.2 每轮处理

`EndPort_Signal.Execute`（`EndPort_Signal.cs:74-208`）与 `EndPort_Mes.Execute`（`EndPort_Mes.cs:78-208`）逻辑相同：

1. 如果客户端为空，监控线程退出。
2. 更新连接状态；断开时按重连间隔尝试 `Client.Reconnect()`。
3. 只有已连接时，才按下标遍历 `ComUnits` 并调用 `Execute()`。
4. 读完所有单元后，锁定写队列并逐项 `Dequeue()`，再调用对应单元的 `Write(result, data)`。
5. 按配置记录周期性日志。
6. 计算 `250 - elapsed`，非负时 `Thread.Sleep()`。

端口内实际列表顺序和实例名称见 [PlcConfigurationSnapshot.md](PlcConfigurationSnapshot.md) 第 2.2、2.3 节。`[ComUnit]` 特性里的数字是工厂类序号，不决定运行顺序。

## 4. 触发、复位与结果码

### 4.1 PLC 到本机

| 单元/入口 | 有效触发 | 触发后行为 | 复位/确认值 |
|---|---:|---|---:|
| `ComUnit_HeartBeat` | 无输入触发 | 周期写心跳 | 不适用 |
| `ComUnit_AcqSignal.Address_Acq` | 1 | 发送 `DeviceID + OrderID` 事件 | 0 |
| `ComUnit_ScanSignal.Address_Acq` | 1 | 通过防呆门限后发送扫码信号 | 0 |
| `ComUnit_ScanSignal.Address_Unload` | 1 | 读取下料条码和余量，发送下料事件 | 0 |
| `ComUnit_LimitVerify.Address_Verify` | 1 | 读取用户账号 | 0 |
| `ComUnit_LimitVerify.Address_Logout` | 1 | 写入“未登录”并触发注销写队列 | 0 |
| `ComUnit_CompInstall.Address_Acq` | 1 | 通过共享防呆门限后发送扫码信号 | 0 |
| `ComUnit_CompInstall.Address_Install` | 1 | 读取零部件条码并发送上机事件 | 0 |
| `ComUnit_CompInstall.Address_Removal` | 1 | 读取条码和状态，发送下机事件 | 0 |
| `ComUnit_ReadMData.Addr_TriggerReadData` | 1 | 读取一组 MES/PLC 数据 | 2 |
| `ComUnit_CodeReplace.Addr_TriggerReadData` | 1 | 读取电芯条码及替换数据 | 0 |
| `ComUnit_EquipState.Addr_EquipState` | 非触发，周期读取 | 值变化时更新 `MesParam.EquipState` | 无 |

复位通常发生在业务判断之前。例如 Scan/CompInstall 先写 `0`，然后才检查防呆时间；防呆抑制只抑制业务事件，不阻止物理复位。

### 4.2 本机到 PLC

| 值 | 含义 | 依据 |
|---:|---|---|
| `1` | OK/成功/放行 | Scan、CompInstall、Limit、CodeReplace 的回写分支都只在 `result=="1"` 时发送业务数据；MES HTTP `resultCode=="0"` 被转换为 PLC `1` |
| `2` | NG/失败 | 所有相关单元把 MES 非成功、数据处理失败或队列写入失败转换为 `2`；`MainForm.cs:975,4063,4073,4291,4506-4509` |
| `3` | 扫码流程超时 | 有效扫码信号 30 秒未完成时排队写 `3`，注释明确为“超时…发送 NG 结果”，`MainForm.cs:516-540` |
| `3` | 账号长度无效 | `LimitVerify` 读到账号且 `account.Length > ID_MaxLength` 时直接写 `3`，`ComUnit_LimitVerify.cs:150-153` |

注意：

- PLC 复位值 `0` 不等于 MES 接口的 `resultCode=="0"`。
- `ComUnit_ReadMData` 的 `2` 是“数据已读取”的确认/复位值，不是 NG 结果。
- `3` 在旧代码中有两个不同业务含义，必须结合所在单元解释。

## 5. 各通讯单元的读写顺序

### 5.1 顺序总表

| 单元 | 每轮读取顺序 | 写回顺序 |
|---|---|---|
| `HeartBeat` | 无读取 | 心跳地址写常量 `1` |
| `AcqSignal` | `Address_Acq` | 成功响应：`Address_Data` → `Address_Result` |
| `ScanSignal` | `Address_Acq` → `Address_Unload` → `Address_UnloadCode` → `Address_UnloadQty` | 有数据响应：`Address_Data` → `Address_Qty` → `Address_Result`；无数据响应：`Address_UnloadResult` |
| `LimitVerify` | `Address_Verify` → `Address_UserID`；随后 `Address_Logout` | `Address_Limit` → `Address_UserName` → `Address_Result`；注销分支写 `Address_UserName="未登录"` |
| `CompInstall` | `Address_Acq` → `Address_Install`/`Address_ComponentCode` → `Address_Removal`/`Address_RemovalCode`/`Address_RemovalState`；周期任务再读 `Address_RemovalCode`/`Address_RemovalQty` | `Address_MaxQty` → `Address_AlertQty` → `Address_UsedQty` → `Address_Data` → `Address_InstallResult` → 成功时清空 `Address_ComponentCode`；无数据响应写 `Address_RemovalResult` |
| `ObtainProcPar` | 无读取 | 数据以逗号连接后，按 `LabelList` 顺序写 10 个目标标签 |
| `ReadMData` | `Addr_TriggerReadData` → `Addr_ReadIntData` → `Addr_ReadStrData` | 只写触发复位值 `2`；无独立通用结果地址 |
| `CodeReplace` | `Addr_TriggerReadData` → `Addr_ReadCodeData` → `Addr_ReadNumData` → `Addr_CodeScanTime` → `Addr_MaterialCode` → `Addr_MaterialUseQty` → `Addr_MaterialUseUp` → `Addr_BatteryNGType` | `Addr_ReadFinish` |
| `EquipState` | `Addr_EquipState` | 无 |
| `UnloadReport` | 未配置 | 若配置：触发→条码→余量→类型，结果为 `Address_UnloadResult` |
| `CompRemoval` | 未配置 | 若配置：触发→条码→状态→类型，结果为 `Address_RemovalResult` |

### 5.2 `ComUnit_AcqSignal`

证据：`ComUnit_AcqSignal.cs:137-249`。

1. 读取 `Address_Acq`，仅接受 `int == 1`。
2. 若 `IsReset=True`，立即写 `0`。
3. 发送 `DeviceID`、`OrderID` 事件。
4. 收到外部设备响应后，在写队列中执行 `Write(result,data)`。
5. 若 `IsSendData=True` 且 `result=="1"`，先写 `Address_Data`。
6. 若 `IsSendResult=True`，随后写 `Address_Result`。
7. 任何数据写失败会把结果改为 `2`；若没有可写结果地址，则返回失败。

现场值为 `IsReset=True`、`IsSendResult=True`、`IsSendData=True`、`IsDataProcess=False`、`DataLength=0`。

### 5.3 `ComUnit_ScanSignal`

证据：`ComUnit_ScanSignal.cs:193-381`。

扫码分支：

1. 读 `Address_Acq`；值为 1 时先写 `0`。
2. 只有距上次有效扫码事件超过 `FoolProofTime=5000 ms`，才发送扫码信号。
3. 写回成功时先写 `Address_Data`，再写 `Address_Qty`，最后写 `Address_Result`。
4. 若数据/余量写失败，不写结果地址。

下料分支：

1. 独立读取 `Address_Unload`；值为 1 时写 `0`。
2. 依次读取条码地址和余量地址。
3. 余量按 `PLC整数 / 100.0` 缩放为字符串。
4. `Write(..., data==null)` 时将 `Address_UnloadResult` 写为 `1` 或 `2`。

注意：该单元的 `CodeLength` 在现场 `.dat` 中有值，但 `ComUnit_ScanSignal` 的执行路径没有引用该属性；18 个实例的 `CodeLength` 不应被描述为实际校验门限。实际条码长度校验只出现在 `ComUnit_CompInstall.cs:326`。

### 5.4 `ComUnit_LimitVerify`

证据：`ComUnit_LimitVerify.cs:128-245`。

1. 若 `Address_Verify` 有效，读触发值 1，写 `0`，再读 `Address_UserID`。
2. 账号长度大于 `ID_MaxLength` 时直接向 `Address_Result` 写 `3`；否则设置内存中的 `VerifyFlag/VerifyAccount`。
3. 若 `Address_Logout` 有效，读触发值 1，写 `0`，再以 `result="1"` 调用本单元写回流程。
4. 正常响应只在 `result=="1"` 时写权限等级和用户名。
5. 当前配置为 `IsSendResult=False`、`IsSendLimit=False`、`IsSendUserName=True`；成功时只写用户名。
6. 当前两个触发地址都为空，故上述入站流程在现场配置下不会从该单元开始。

### 5.5 `ComUnit_CompInstall`

证据：`ComUnit_CompInstall.cs:265-563`。

读取顺序：

1. `Address_Acq` 扫码触发。
2. `Address_Install` 上机触发，随后读 `Address_ComponentCode`。
3. `Address_Removal` 下机触发，随后读 `Address_RemovalCode` 和 `Address_RemovalState`。
4. 工装跟踪开启且超过 3600 秒时，再读 `Address_RemovalCode` 和 `Address_RemovalQty`，读完将 `Address_RemovalQty` 写 `0`。

防呆实现：

- `Address_Acq` 和 `Address_Install` 共用一个 `dateTime` 字段。
- 任一分支成功接受事件后，另一个分支在随后 5000 ms 内也可能被抑制。
- 复位写 `0` 发生在防呆判断之前。

写回顺序：

1. `Address_MaxQty`
2. `Address_AlertQty`
3. `Address_UsedQty`
4. `Address_Data`
5. `Address_InstallResult`
6. `result=="1"` 时向 `Address_ComponentCode` 写空字符串
7. 无数据响应时改走 `Address_RemovalResult`

### 5.6 `ComUnit_ReadMData`

证据：`ComUnit_ReadMData.cs:90-161`。

1. 读触发地址，只接受 `int == 1`。
2. 先读 `Addr_ReadIntData`，再读 `Addr_ReadStrData`。
3. 合并数组使用 `strData.Concat(intData)`，所以下游数据顺序是“字符串组在前、整数组在后”。
4. 合并后 `dataArr[0]` 被强制替换为 `MesParam.Instance.MachineNo`，原第一字段被丢弃。
5. 按 `DataType` 构造 Coil/Battery/Exclude 数据对象。
6. 若 `IsReset=True`，最后向触发地址写 `2`。

现场 `DataType`：正/负极料卷为 `Coil`，C/D/E 为 `Battery`，整机踢废为 `Exclude`。

### 5.7 `ComUnit_CodeReplace`

证据：`ComUnit_CodeReplace.cs:160-298`。

1. 读触发值 1，先写 `0`。
2. 依次读电芯条码、电芯编码。
3. 若五个扩展地址均非空且有效，再依次读扫码时间、物料码、消耗量、完成标志、NG 类型。
4. 物料消耗量的每个元素按 `PLC整数 / 100.0` 缩放。
5. 保存替换记录后，等待 MES 响应。
6. MES 写入队列的回写路径只写 `Addr_ReadFinish`，不向其他地址写业务结果。

### 5.8 `ComUnit_ObtainProcPar`

证据：`ComUnit_ObtainProcPar.cs:40-49`；`MesMoudle/MesParamSet.cs:188-195`。

该单元只实现 `Write`。调用方把参数数组以逗号连接后交给 `PLC.dll`；`PLC.dll` 再按 `LabelList` 分组顺序写入。

现场 `GetProcessPar()` 只返回 7 个值：

```text
CatTier_Std
AnoTier_Std
SepaTension_Std * 100
CatFeedLength_Std * 100
CatCoilTension_Std * 100
AnoFeedLength_Std * 100
AnoCoilTension_Std * 100
```

但 `.dat` 的 `Address_ObtainPar` 有两层不匹配：

1. 地址配置有 10 个标签，源码只产生 7 个值。
2. `SysParam.Enable_ObtainParam=False`，当前不会调用该写队列。

因此现场没有证据证明参数下发正在工作；迁移时不能把这个单元写成可用的 10 参数协议。

### 5.9 `ComUnit_EquipState`

证据：`ComUnit_EquipState.cs:39-68`。

每 250 ms 读一次 `ZJ_MES_SBZTShangBao[0]`。读到整数后仅在值变化时更新内存中的 `MesParam.EquipState`，本单元不向 PLC 写结果。

### 5.10 未配置单元

- `ComUnit_UnloadReport`：源码在 `ComUnit_UnloadReport.cs:105-172` 实现触发→条码→余量→类型读取，以及结果写回；现场 `.dat` 没有实例。
- `ComUnit_CompRemoval`：源码在 `ComUnit_CompRemoval.cs:106-173` 实现触发→条码→状态→类型读取，以及结果写回；现场 `.dat` 没有实例。

## 6. 地址列表的读写顺序与分组

旧 `PLC.dll`（SHA-256 `1F8F4F2B7E065276B881FF5FE87377D6EAEF2259F9AB594FA176C1A6D48D6154`）对 `AddrInfo_OMRON_EIP` 的处理规则如下：

- 读取：按 `LabelList` 中外层列表顺序逐组读取；每组通过 `ReadTag` 读出数组，再依次加入结果集合。
- 写入：用 `SplitChar=','` 切分输入，每批最多 40 个值，并按 `LabelList` 分组顺序依次调用 `WriteTag`。
- 数值 `StorageType=VALUE` 使用整数数组写入；文本 `StorageType=CHAR` 使用字符串数组写入。
- 如果输入值组数与标签组数不相等，或某组长度不一致，写入立即返回 `false`。

这说明：

- C/D/E 电芯数据的分组 `[1..40]`、`[41..62]` 保持配置顺序。
- `Address_ObtainPar` 的 10 个标签被视为同一组，但当前只有 7 个输入值，长度检查会失败。
- `AddressType=0/1/2` 是旧配置中的原始判别值；未找到公开枚举或说明。现场可按“0=显式复合组、1=单标签、2=数组”理解，但其正式定义仍为待确认。

## 7. 数据缩放与格式

旧代码没有发现可配置的通用缩放系数；缩放均硬编码在业务代码中。

| 数据路径 | 缩放 | 证据 |
|---|---|---|
| ScanSignal 下料余量 | `PLC整数 / 100.0` | `ComUnit_ScanSignal.cs:259-263` |
| CodeReplace 物料消耗量 | `PLC整数 / 100.0`，逐元素转换 | `ComUnit_CodeReplace.cs:224-239` |
| MES 极卷尺寸/张力/风速/电压等 | 大多数使用 `int.Parse(value[n]) / 100.0`，格式化为两位小数 | `DataSet/ParamSet_Mes.cs:82-120` |
| MES 电芯工位尺寸/张力等 | 大多数使用 `int.Parse(value[n]) / 100.0`，格式化为两位小数 | `DataSet/ParamSet_Mes.cs:281-425` |
| ObtainProcPar 指定参数 | 下发给 PLC 前乘 100 并取整数 | `MesMoudle/MesParamSet.cs:188-195` |

计数、状态、条码、判定码和文本不统一应用 `/100`。例如 `CoilTension` 是缩放值，`CutterNum` 保留原整数文本。迁移时不能只根据字段名推断缩放。

## 8. 断线重连与写队列

### 8.1 重连

端点层行为：

1. 已连接时每轮调用 `ConnectedState()`，用 `Client.Connected` 刷新端点状态。
2. 状态变为断开后触发 `OnConnectedEvent()`。
3. 未连接时，若 `reconnectWatch` 未运行或已超过 200 ms，调用 `Client.Reconnect()`。
4. 成功则清零计数和定时器；失败则重启定时器，并每隔 50 次记录一次重连失败。
5. 断线期间不执行任何 `ComUnit.Execute()`，也不清空写队列。

`PLC.dll` 的 EIP 客户端行为：

1. `Reconnect()` 先 `Close()`，再 `Connect()`。
2. `Close()` 尝试注销 EIP session，关闭并释放 TCP socket。
3. `Connect()` 最多 ping `PingNum=3` 次，每次超时 `PingTimeOut=3000 ms`。
4. `IsBindLocal=False` 时不绑定 `LocalIP/LocalPort`。
5. 随后连接 `RemoteIP:RemotePort=192.168.3.100:44818` 并注册 EtherNet/IP session。

端点没有指数退避。由于 200 ms 检查与 250 ms 主循环叠加，实际重试尝试间隔不会短于一个主循环，并且 ping 可能使一次尝试持续更久。

### 8.2 写队列

每个 `EndPort` 各有一个 `Queue<(ComUnit, result, data)>`：

- 入队：`AddExecuteUnit` 在锁内调用 `Enqueue`。
- 范围：只承载上层业务响应。心跳写、触发复位写、`ReadMData` 的复位 `2`、CodeReplace 的复位 `0`、工装次数清零等都直接发生在 `Execute()` 中，不经过该队列。
- 非持久化：队列只在内存中，程序退出或端点重建即丢失。
- 不设上限：断线或写入阻塞期间可持续增长。
- 出队：每轮读取结束后，在同一监控线程中按 FIFO 顺序清空当时已有的全部条目。
- 写失败：`Execute` 忽略 `Write()` 的返回值；条目已经出队，不会重回队首，也没有重试或失败持久化。
- 连接期间新入队项若发生在清空过程中，会因队列锁等待，留到后续轮次处理。

因此旧实现不是可靠消息队列。迁移可以保留业务事件顺序，但应明确是否要修复“写失败即丢失”和“断线队列无上限”的既有行为；在获得业务确认前不能静默改变协议结果语义。

## 9. 现场配置中的不可达项与冲突

### 9.1 已配置但不能按表面能力运行

| 项目 | 事实 | 影响 |
|---|---|---|
| `ComUnit_LimitVerify` | `Enable=True`，但 `Address_Verify`、`Address_Logout` 为空；`VerifyFlag` 只在 `ComUnit_LimitVerify.cs:157` 置真 | 现场没有该权限流程的 PLC 入口 |
| `ComUnit_ObtainProcPar` | `Enable=True`，但 `SysParam.Enable_ObtainParam=False`；10 个地址对 7 个参数 | 当前不下发；开启后当前长度仍无法通过 `PLC.dll` 写长度校验 |
| 负极/正极工单扫码 | `Enable=True`，下料五个地址为空 | 只能作为上料/命令扫码信号使用 |
| `ComUnit_UnloadReport` | 源码有定义 | 现场无实例、无地址 |
| `ComUnit_CompRemoval` | 源码有定义 | 现场无实例、无地址 |

### 9.2 源码/配置描述告警

1. `ComUnit_AcqSignal` 的 `DataLength=0`，而 `IsSendData=True`。若外部返回非空字符串，代码先写数据，再因 `data[0].Length != 0` 把结果改成 `2`。这会形成“数据已写但结果 NG”的 Observation，需现场确认是否为刻意设计。
2. `ComUnit_ScanSignal.Address_Qty` 的属性说明写成 `PLC->MES`，但实际代码在 `ComUnit_ScanSignal.cs:314` 向 PLC 写值。上表按代码标为 W。
3. `ComUnit_CompInstall` 的最大次数、预警次数、已使用次数说明也写 `PLC->MES`，但实际在第 447/460/473 行向 PLC 写值。
4. `ComUnit_ObtainProcPar.Address_ObtainPar` 的描述写 `PLC->MES`，实际只实现本机向 PLC 写。
5. `ComUnit_ScanSignal.CodeLength` 有现场值，但执行路径未引用，不能把它当成实际校验逻辑。
6. `ComUnit_CompInstall` 的扫码信号和上机触发共享同一个防呆时间字段，可能互相抑制。
7. 心跳对同一地址持续写 `1`，没有发现 `0/1` 翻转逻辑。PLC 是否按电平还是外部周期看门狗解释该值，需结合 PLC 程序确认。

### 9.3 待确认

- `GXL_D.*`、`AMQ_MES*`、`BMQ_MES*`、`CDP_MES*`、`DDP_MES*`、`EDP_MES*` 等 EIP 符号在 PLC 工程中的实际变量定义、字节布局、数组元素类型和物理偏移。
- `AddressType=0/1/2` 在 `PLC.dll` 中无公开枚举，现仅能按配置形状和调用行为推断。
- PLC 程序如何消费心跳恒值、结果码 `3` 和“先复位后防呆”的时序。
- 现场是否存在与本快照不同的 PLC 工程或后来未回传的运行配置。

## 10. 源码追溯索引

| 语义 | 旧源码/配置 |
|---|---|
| 单元列表加载与保存 | `ComModule/EndPort.cs:324-370` |
| Signal 循环、重连、队列排空 | `ComModule/EndPort_Signal.cs:66-225` |
| MES 循环、重连、队列排空 | `ComModule/EndPort_Mes.cs:70-226` |
| 连接状态与客户端重连入口 | `ComModule/EndPort.cs:197-257` |
| 通用启停及读写接口 | `ComModule/ComUnit.cs:30-51` |
| 心跳 | `ComModule/ComUnit_HeartBeat.cs:35-60` |
| AcqSignal | `ComModule/ComUnit_AcqSignal.cs:137-249` |
| ScanSignal | `ComModule/ComUnit_ScanSignal.cs:193-383` |
| LimitVerify | `ComModule/ComUnit_LimitVerify.cs:128-245` |
| ReadMData | `ComModule/ComUnit_ReadMData.cs:90-161` |
| CodeReplace | `ComModule/ComUnit_CodeReplace.cs:160-298` |
| CompInstall | `ComModule/ComUnit_CompInstall.cs:265-563` |
| ObtainProcPar | `ComModule/ComUnit_ObtainProcPar.cs:40-49` |
| EquipState | `ComModule/ComUnit_EquipState.cs:39-69` |
| 未配置的下料/拆卸类 | `ComModule/ComUnit_UnloadReport.cs:105-172`、`ComModule/ComUnit_CompRemoval.cs:106-173` |
| 启动加载与事件注册 | `MESAPP/MainForm.cs:284-346` |
| 扫码 30 秒超时 | `MESAPP/MainForm.cs:482,516-540` |
| 权限校验/结果回写 | `MESAPP/MainForm.cs:874-977` |
| ReadMData 数据缩放映射 | `DataSet/ParamSet_Mes.cs:82-120,281-420` |
| 参数下发数组 | `MesMoudle/MesParamSet.cs:188-195` |
| EIP 数组读写及重连细节 | 随旧项目交付的 `MESAPP/Resources/Import/PLC.dll`，SHA-256 `1F8F4F2B7E065276B881FF5FE87377D6EAEF2259F9AB594FA176C1A6D48D6154` |
| 运行文件 | `SysConfig/SysParam/SysParam.ini`、`SysConfig/PLC/PLCCom.ini`、`SysConfig/PLC/OMRON_EIP/ComUnit_Com_Signal.dat`、`SysConfig/PLC/OMRON_EIP/ComUnit_Com_Mes.dat` |

