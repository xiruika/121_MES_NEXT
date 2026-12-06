# S3-12 双端口 38 实例完整模拟回归报告

> 验收日期：2026-12-06（Asia/Shanghai）  
> 项目：`E:\代码\CSharpProjects\121MES.Next`  
> 范围：PLC Signal/MES 双端口、S0 38 个通讯单元实例、完整启动执行停止和重新启动  
> 现场设备：未连接

## 1. 结论

S3-12 代码级和模拟 PLC 回归通过。Signal 端口 30 个实例、MES 端口 8 个实例
可以按 S0 顺序完整装配、连接、轮询、处理写入、断线恢复、停止、释放并重新启动。

必须区分以下三种状态：

| 证据类型 | 状态 | 说明 |
|---|---|---|
| 代码级通过 | 通过 | 两端口、38 实例、579 个叶子标签、生命周期和错误处理自动测试通过 |
| 模拟 PLC 通过 | 通过 | 使用 `LegacyPlcSimulator`，不连接现场 PLC |
| 真实 PLC 现场验证 | 待现场验证 | 未取得真实 PLC 连接、物理变量映射和 I/O 时序验收证据 |

本报告不能作为现场 PLC 验收通过证明。

## 2. S0 数据来源

测试配置来自现有 S0 证据，没有修改旧 `.dat`：

- `ComUnit_Com_Signal.dat`：30 个对象，SHA-256
  `0394601CC4397D17FF785D8E8EE0E6538A8723BE8B589D09275A69A40F7F0B32`。
- `ComUnit_Com_Mes.dat`：8 个对象，SHA-256
  `0F9BF6339F6D2B5FBFCBE12D41D444A4ACFBD1D442357A85F89E44E774DF0858`。
- 两个 `.dat` 通过旧 .NET Framework 4.8 运行时只读反序列化核对。
- 地址与执行顺序同时参照
  `docs/Migration/S0/PlcConfigurationSnapshot.md`。
- 旧源文件未写入、未改名、未重新序列化。

核对时修正了测试快照中 CodeReplace 字符串标签的人为 `S ` 前缀。旧 `.dat`
的 `AddrLabel` 实际不包含该前缀，字符串类型由
`StorageType=CHAR`、`DataType=STRING` 表达。

## 3. 端口与实例

| 端口 | 类型 | 实例数 | 客户端数 | 实际顺序 |
|---|---|---:|---:|---|
| `Com_Signal` | `Signal` | 30 | 1 | HeartBeat、AcqSignal、18×ScanSignal、LimitVerify、8×CompInstall、ObtainProcPar |
| `Com_Mes` | `Mes` | 8 | 1 | 6×ReadMData、CodeReplace、EquipState |

校验结果：

- 两端口客户端互不相同。
- 38 个实例 Key 全局唯一。
- Signal 30 个、MES 8 个执行顺序逐项匹配 S0。
- 每个实例的全部地址槽名称和数量完整。
- 配置展开后共 579 个唯一叶子标签，重复数为 0。
- 测试地址中不存在旧测试前缀 `TEST.`。
- `UnloadReport`、`CompRemoval` 未计入 38 个 S0 实例。

端口网络配置保持 S0：

```text
PlcType      = OmronEip
RemoteIp     = 192.168.3.100
RemotePort   = 44818
LocalIp      = 192.168.3.161
LocalPort    = 8000
IsBindLocal  = false
PingNum      = 3
PingTimeout  = 3000
PollInterval = 250 ms
```

## 4. 运行回归

新增 `tests/121MES.Tests/PlcFullRuntimeRegressionTests.cs`，共 5 项测试。

| 测试 | 结果 |
|---|---|
| 两端口、38 实例、顺序、Key、地址槽、579 标签 | 通过 |
| 独立连接、双端口并行轮询、完整执行顺序、断线恢复、FIFO 写、false 结果 | 通过 |
| 读异常和写异常可观察，失败请求保留 | 通过 |
| 心跳禁用时只移除 HeartBeat，其余 29 个 Signal 实例保持顺序 | 通过 |
| 插件停止、客户端释放、再次启动和资源重建 | 通过 |

覆盖的模拟场景：

- 两端口独立连接。
- 两端口并行轮询。
- 每端口内部顺序执行和独占客户端访问。
- 30/8 个实例完整执行路径。
- 多写请求 FIFO。
- 执行返回 `false` 记录失败，后续单元继续。
- 写入返回 `false` 保留写入结果、数据和单元 Key。
- PLC 读写异常保留原始异常引用。
- 断线后按 200 ms 当前重连策略恢复。
- 心跳禁用。
- 停止后轮询任务归零。
- 再次启动使用新的端口管理器和 2 个新客户端。
- 旧客户端只释放一次，事件订阅归零。

模拟输入只用于避免 S0 触发，不写回 S0 基准：

- 数值地址读取值设为 `0`。
- 字符串地址读取值设为空字符串。
- `MesParam.xml` 不属于两个 `.dat` 的快照范围，因此模拟配置的
  `MachineNo` 保持空字符串。

## 5. 自动测试结果

规定命令：

```text
dotnet test .\121MES.Next.sln --nologo --no-restore
```

结果：

```text
全量通过：354
全量失败：0
跳过：0
总计：354
```

PLC 专项过滤：

```text
FullyQualifiedName~Plc|FullyQualifiedName~ComUnit|FullyQualifiedName~CommunicationUnit
通过：240
失败：0
跳过：0
```

S3-12 完整回归：

```text
PlcFullRuntimeRegressionTests
通过：5
失败：0
跳过：0
```

统计口径：

| 项目 | 数量/结果 |
|---|---|
| 全量通过 | 354 |
| 全量失败 | 0 |
| 跳过 | 0 |
| PLC 专项通过 | 240 |
| S3-12 新增回归 | 5 |
| 直接双端口装配专项 | 1 |
| 双端口运行、异常、禁用、生命周期断言 | 4 |
| 38 实例完整启用回归 | 通过 |
| 真实 PLC | 待现场验证 |

## 6. 未覆盖和现场待验证

以下内容没有纳入本次模拟通过：

1. 192.168.3.100:44818 的真实连接、登录和断线恢复。
2. OMRON EIP 符号名到 PLC 程序区的物理映射。
3. 579 个标签的真实 PLC 数据类型、数组边界、字符串编码和读写权限。
4. 真实 PLC 读、写和同步阻塞调用耗时。
5. 真实触发时序、复位时序、防呆和结果回写时序。
6. 多个业务插件与 PLC 插件之间的真实并发。
7. UnloadReport、CompRemoval 的现场实例和地址。
8. `MachineNo`、MES HTTP 服务和上层业务闭环。

在上述项目取得真实现场证据前，只能声明“代码级通过”和“模拟 PLC 通过”，
不得声明真实 PLC 或产线验收通过。
