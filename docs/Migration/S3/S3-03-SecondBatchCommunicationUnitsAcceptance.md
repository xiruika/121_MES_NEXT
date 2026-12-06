# S3-03 第二批通讯单元迁移验收报告

> 验收日期：2026-12-05（Asia/Shanghai）  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 新项目：`E:\代码\CSharpProjects\121MES.Next`  
> 范围：`ComUnit_LimitVerify`、`ComUnit_EquipState`、`ComUnit_ReadMData`

## 1. 结论

三个旧通讯类已逐行完整阅读并完成代码级迁移。协议地址、数据类型、读写顺序、
复位规则、返回布尔语义、权限结果回写和 MES 数据转换均由模拟 PLC 验证。

- 全量自动测试：通过 `232` 项，失败 `0` 项，跳过 `0` 项。
- 本批专项及端口顺序回归：通过 `45` 项。
- 未连接真实 PLC，现场协议 I/O 和 PLC 程序握手仍需联调。
- 未修改或重新推断任何生产 PLC 地址；新单元继续直接保存并传递旧
  `PLC.AddrInfo`。

验收状态：

| 项目 | 状态 |
| --- | --- |
| 旧项目三个类完整阅读 | 通过 |
| 地址字段与访问方向保留 | 通过 |
| 原读写顺序与复位值 | 通过 |
| 原数据类型与转换规则 | 通过 |
| 权限校验边界拆分 | 通过 |
| 模拟 PLC 正常与异常场景 | 通过 |
| `.NET 10` 构建与全量回归 | 通过 |
| 真实 PLC 现场读写 | 未执行，待现场验收 |

## 2. 代码落点

| 单元 | 新实现 |
| --- | --- |
| `ComUnit_LimitVerify` | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/ComUnit_LimitVerify.cs` |
| `ComUnit_EquipState` | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/ComUnit_EquipState.cs` |
| `ComUnit_ReadMData` | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/ComUnit_ReadMData.cs` |
| 旧枚举与转换模型 | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/ReadMDataData.cs` |
| 事件载荷 | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/CommunicationUnitSignals.cs` |
| 注册助手 | `121.Plugins/02.Device/PLC/Plc/CommunicationUnits/PlcCommunicationUnitRegistration.cs` |

所有单元继续使用旧 `AddrInfo`，没有把 `LabelList`、地址类型、分段信息或复合读写
拆成字符串再重建。

## 3. 职责边界

`ComUnit_LimitVerify` 的实际 I/O 主责是 PLC 通讯，因此保留在 DevicePlugin：

- 读取校验/注销触发。
- 复位触发地址。
- 读取 PLC 用户账号。
- 超长账号直接写结果 `"3"`。
- 发布 `VerifyRequested` / `LogoutRequested`。
- 根据 Access 返回结果写权限等级、用户名和结果码。

DevicePlugin 不调用 MES 登录、不执行离线 MySQL 兜底、不保存当前登录操作员，也不
复制权限降级逻辑。刷卡登录和权限合并由后续 `01.Access` 实现；Access 完成一次
判定后，通过所属端口写队列调用同一 `ComUnit_LimitVerify.WriteAsync`，避免两份
权限回写实现。

`ComUnit_EquipState` 只发布设备状态变化；MES 状态上报由 `03.Integration` 消费。
`ComUnit_ReadMData` 只读取/转换 PLC 数据并发布事件，不直接调用 MES。

## 4. 保留项对照

### 4.1 LimitVerify

地址：

- `Address_Verify`
- `Address_Logout`
- `Address_UserID`
- `Address_Result`
- `Address_Limit`
- `Address_UserName`

校验顺序：

1. 读 `Address_Verify`，只接受 `int == 1`。
2. 先向 `Address_Verify` 写 `"0"`。
3. 再读 `Address_UserID`。
4. 账号长度 `> ID_MaxLength` 时，不经 Access，直接向 `Address_Result` 写 `"3"`。
5. 长度有效时发布账号；不在此处执行 MES 登录。
6. 再处理 `Address_Logout`；触发时写 `"0"`，随后发布注销请求。

写回顺序与条件：

- 仅 `result == "1"` 时处理权限等级和用户名。
- `Address_Limit` → `Address_UserName` → `Address_Result`。
- 注销回写使用权限 `"-1"`、用户名 `"未登录"`、结果 `"1"`。
- `result != "1"` 时仍按配置写原结果码，不擅自改码。

### 4.2 EquipState

- 地址：`Addr_EquipState`。
- 只接受读取结果首元素为 `int`。
- 同一状态重复读取不重复发布。
- 状态变化时更新 `EquipState` 并发布 `EquipStateChanged`。
- 空值、空数组、非整数、读取失败均返回 `false`。
- 本单元不向 PLC 写结果。

### 4.3 ReadMData

地址：

- `Addr_TriggerReadData`
- `Addr_ReadIntData`
- `Addr_ReadStrData`

执行顺序：

1. 读触发地址，只接受 `int == 1`。
2. 先读 Int 数据，再读 String 数据。
3. Int 读失败时短路，不再读 String。
4. 两个数组都非空时，按 `String.Concat(Int)` 顺序转成字符串数组。
5. 首项替换为 MES `MachineNo`；`MachineNoProvider` 用于读取运行时当前值。
6. 按 `Coil/Battery/Exclude` 执行旧字段和值转换。
7. 发布 `MDataReceived`。
8. `IsReset=true` 时最后向触发地址写 `"2"`。

即使数据读取失败或数据类型无效，旧实现仍会尝试复位 `"2"`；新实现保留该行为。
`"2"` 表示“数据已读取/确认”，不是 MES NG 结果。

`Coil/Battery/Exclude` 转换保留：

- `/100.0` 后使用两位小数的格式。
- `"1"`/`"0"` 到 OK/NG、正极/负极、C/D/E 工位的映射。
- Battery 的条件字段块和 71/73 列兼容阈值。
- Exclude 工位 1～8 与四类原因码映射。
- 原 `SetValue` 中转换异常被吞掉并保留部分已赋值字段的行为。

## 5. 模拟 PLC 验收

| 场景 | LimitVerify | EquipState | ReadMData | 结果 |
| --- | --- | --- | --- | --- |
| 正常触发与读取顺序 | 通过 | 通过 | 通过 | 通过 |
| 空地址/空标签 | 通过 | 通过 | 通过 | 通过 |
| 通信返回失败 | 通过 | 通过 | 通过 | 通过 |
| 通信抛出异常 | 标记 Faulted | 标记 Faulted | 标记 Faulted | 通过 |
| 非整数/异常数据 | 通过 | 通过 | 部分转换/失败码 | 通过 |
| 超长账号 | 写 `"3"` | 不适用 | 不适用 | 通过 |
| 重复触发/重复状态 | 不去重 | 仅变化发布 | 不去重 | 通过 |
| 复位失败 | 保留旧返回语义 | 不适用 | 仍发布已转换数据 | 通过 |
| 端口注册顺序 | LimitVerify → EquipState → ReadMData | 通过 | 通过 | 通过 |
| 原始结果码 `"1"/"2"/"3"` | 通过 | 不适用 | `"2"` 仅作复位 | 通过 |

## 6. 自动验证

构建和全量测试：

```text
dotnet test .\121MES.Next.sln --nologo --no-restore
```

结果：

```text
通过: 232
失败: 0
跳过: 0
总计: 232
```

本批专项筛选：

```text
通过: 45
失败: 0
跳过: 0
总计: 45
```

首次全量并行执行时，既有 Socket 全局 `BinaryFormatter` 开关测试出现一次偶发
并发失败；该测试单独复跑通过，随后完整全量再次执行 `232/232` 通过。本批未修改
该模块。

## 7. 未覆盖边界

以下项目不能由模拟 PLC 代替：

1. 真实 OMRON EIP 标签、字节布局、数组长度和空值表现。
2. 现场 PLC 对校验/注销/数据读取触发和复位值的消费时序。
3. 真实断线、超时、重连及旧 `PLC.dll` 下层异常分类。
4. Access 插件订阅两个身份事件后的刷卡登录和权限合并闭环。
5. Integration 插件消费 `EquipStateChanged` / `MDataReceived` 后的 MES 上报。
6. 旧传输/设备 CSV 日志格式在新日志服务中的最终落盘兼容。
7. 旧 `.dat` 到新运行配置的地址绑定和启停流程。

这些项目保持“待联调/待后续阶段”，不得据本报告标记为真实生产协议已验收。
