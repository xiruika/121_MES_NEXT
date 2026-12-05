# PLC.dll .NET 10 兼容性验证报告

## 1. 结论

**结论：现有 `PLC.dll 1.0.23.1211` 建议暂时保留，作为迁移基线继续验证。**

本次验证得到的是“可加载、可反射、可安全创建 Beckhoff 对象、可设置参数”的兼容性证据，不代表 PLC 通讯功能已通过验证。

允许保留的条件：

1. 宿主固定以 **x64** 进程运行。
2. `PLC.dll`、`TwinCAT.Ads.dll 2.0.10.0`、原生 `TcAdsDll.dll 2.11.0.41 x64` 作为一个完整依赖包部署。
3. 在目标现场完成 Connect、Reconnect、Read、Write 和异常恢复测试。
4. 如果供应商提供正式支持 .NET 10 的新版本，应优先评估替换。

不允许据此直接判定：

- TwinCAT ADS 通讯已经可用。
- 真实 PLC 地址、数据类型和读写时序已经兼容。
- 目标现场的 TwinCAT AMS Router、许可证、网络和路由配置已经满足要求。

## 2. 验证环境

| 项目 | 值 |
|---|---|
| 操作系统 | Microsoft Windows 10.0.19045 |
| 运行时 | .NET 10.0.14 |
| 进程架构 | x64 |
| UI 框架 | Microsoft.WindowsDesktop.App 10.0.0，同时验证 WPF 与 WinForms |
| 真实 PLC | 未连接 |

验证方法：

- 使用 REA 对 PE/CLI 元数据、程序集引用和 P/Invoke 声明做静态检查。
- 使用独立 x64 .NET 10 探针加载实际程序集并调用不涉及网络的 API。
- 未调用 `Connect`、`Reconnect`、`Read`、`Write`。
- `Close` 仅在从未连接的 Beckhoff 对象上调用。

## 3. 文件身份

| 文件 | 版本 | 大小 | SHA-256 |
|---|---:|---:|---|
| `PLC.dll` | 1.0.23.1211 | 69,120 | `1f8f4f2b7e065276b881ff5fe87377d6eaef2259f9ab594fa176c1a6d48c6154` |
| `TwinCAT.Ads.dll` | 2.0.10.0 | 139,264 | `48f7c256656a0e05300bff97a8bc7714f32d332cdfc3e696a61603c98342a85c` |
| `TcAdsDll.dll` | 2.11.0.41 | 627,200 | `39b38ac175b0127d7a3f75602a169365967f461022a32b336e5b9ae0f68b72d5` |

主要 REA Evidence：

- `PLC.dll` 静态身份：`ev_cc51fcda4586b340a583726ad068ed1bac3c14fc9037fb773d6c890da957dd5e`
- `TwinCAT.Ads.dll` 静态身份：`ev_5fe278511a458952b121bdec3e5f0f564741eaf99ce9a847707488afcd74e7c8`
- `TcAdsDll.dll` 静态身份：`ev_e11d26c1a16e5ab99266f2ded3da9e4a733f5cc2c8fa89926b4bb4635ff5125f`
- `TwinCAT.Ads.dll` P/Invoke 边界：`ev_2f23d7470a0dac2f391ad48321490bb47dcaf750622bddd2905a1c91f6409d2a`

## 4. 实际依赖

### 4.1 PLC.dll

观察结果：

- 托管 PE/CLI 程序集。
- 程序集版本：`PLC, Version=1.0.23.1211`。
- AnyCPU IL，没有可执行入口点。
- 目标框架特性：`.NETFramework,Version=v4.8`。
- 程序集引用：
  - `mscorlib, Version=4.0.0.0`
  - `System, Version=4.0.0.0`
  - `System.Core, Version=4.0.0.0`
  - `System.Windows.Forms, Version=4.0.0.0`
  - `TwinCAT.Ads, Version=2.0.10.0, PublicKeyToken=180016cd49e5e8c3`
- `PLC.dll` 自身没有 P/Invoke 声明。

### 4.2 TwinCAT.Ads.dll

观察结果：

- 强命名 AnyCPU 托管程序集。
- 程序集版本：`TwinCAT.Ads, Version=2.0.10.0`。
- 元数据运行时版本：`v2.0.50727`。
- 程序集引用：
  - `mscorlib, Version=2.0.0.0`
  - `System, Version=2.0.0.0`
  - `System.Windows.Forms, Version=2.0.0.0`
- 存在 40 个 P/Invoke 入口。
- 主要原生模块：
  - `tcadsdll.dll`
  - `kernel32.dll`
  - `kernel32`
- 调用范围包括 `AdsPortOpen/Close`、同步读写、状态读取、设备通知、超时和 AMS Router 通知。

### 4.3 TcAdsDll.dll

观察结果：

- 无 CLI 头的原生 PE DLL。
- 机器类型：`0x8664`，即 **x86_64**。
- 版本：`2.11.0.41`。
- 当前 x64 环境可成功 `NativeLibrary.Load`。
- 以下导出存在：
  - `AdsGetDllVersion`
  - `AdsPortOpen`
  - `AdsPortClose`
  - `AdsSyncReadReqEx2`
  - `AdsSyncWriteReqEx`

系统级 TwinCAT AMS Router 是否存在、运行和允许路由，本次未验证。

## 5. .NET 10 加载结果

在 x64 .NET 10 进程并同时提供 `TwinCAT.Ads.dll`、`TcAdsDll.dll` 的情况下：

- `TwinCAT.Ads.dll` 加载成功。
- `PLC.dll` 加载成功。
- `PLC.dll` 的 54 个类型全部可枚举。
- 类型加载异常数：0。
- `PLC.BaseCom`、`PLC.BECKHOFF_ADS`、`PLC.EthernetStruct` 均存在。
- `PLC.AddrInfo` 及三个派生类型均存在。

对照组：

- 仅加载 `PLC.dll`、不提供 `TwinCAT.Ads.dll` 时，创建 `PLC.BECKHOFF_ADS` 失败。
- 实际异常为 `FileNotFoundException`，请求程序集为 `TwinCAT.Ads, Version=2.0.10.0`。

因此，`PLC.dll` 的反射枚举本身不能证明 Beckhoff 通讯路径可用；实际创建 Beckhoff 实现必须能够解析 TwinCAT 依赖。

## 6. BaseCom 与 Beckhoff API

### 6.1 已确认的方法签名

`PLC.BaseCom` 包含：

| 方法 | 返回值 |
|---|---|
| `CreateInstance(string, EthernetStruct)` | `PLC.BaseCom` |
| `SetParams(string, string)` | `bool` |
| `Connect()` | `bool` |
| `Reconnect()` | `bool` |
| `Close()` | `bool` |
| `Read(ref object[], AddrInfo)` | `bool` |
| `Write(AddrInfo, string)` | `bool` |

`PLC.BECKHOFF_ADS` 覆盖 Connect、Reconnect、Close、Read、Write，并增加：

- Bool、Word、DWord、Real、String 数组读写。
- `ReadState`。
- `CreateVarHandle`、`DeleteVarHandle`。
- PLC 时间数据读写。
- `AmsPort` 设置。

### 6.2 BaseCom.CreateInstance

实际调用结果：

- 使用 `EthernetStruct.PlcType = BECKHOFF_ADS`。
- `CreateInstance` 成功。
- 返回对象类型：`PLC.BECKHOFF_ADS`。

结论：在完整的 x64 依赖集合下，`BaseCom.CreateInstance` 可以直接使用。

### 6.3 SetParams

在创建的 Beckhoff 对象上实际验证：

| 键 | 值 | 结果 |
|---|---|---|
| `Section` | `PLCProbe` | `true` |
| `RemoteIP` | `127.0.0.1.1.1` | `true` |
| `RemotePoint` | `851` | `true` |
| `IsBindLocal` | `false` | `true` |
| `PingNum` | `1` | `true` |
| `PingTimeOut` | `1000` | `true` |

注意：

- 对 Beckhoff 实现，端口键名实际为 `RemotePoint`。
- `RemoteIP` 在该实现中按 AMS Net ID 解析，应使用 AMS Net ID 格式，而不是普通 IP 地址。
- 参数设置成功不代表 AMS 路由和 PLC 通讯成功。

### 6.4 Connect、Reconnect、Close

静态调用链观察：

- `Connect` 创建并调用 `TwinCAT.Ads.TcAdsClient.Connect`，随后调用 `ReadState`。
- `Reconnect` 先关闭旧客户端，再创建新客户端、重新连接并读取状态。
- `Close` 检查连接状态，删除变量句柄并释放 `TcAdsClient`。

运行时验证：

- 在从未连接的对象上调用 `Close()` 返回 `true`。
- 调用后 `Connected` 为 `false`。

未验证：

- `Connect`。
- `Reconnect`。
- 已连接状态下 `Close` 对 ADS 端口和变量句柄的回收。

### 6.5 Read、Write

静态证据确认：

- 方法存在且签名可解析。
- Beckhoff `Read` 分派到 Bool、Word、DWord、Real、String 等类型读取。
- Beckhoff `Write` 分派到对应类型写入。
- 底层依赖 TwinCAT ADS 同步读写和原生 `TcAdsDll.dll`。

未执行原因：没有 PLC 连接和有效地址信息，执行不能形成有效的通讯兼容性结论。

## 7. AddrInfo 及派生类型

以下类型均可实例化并读取基础地址信息：

| 类型 | 默认 `GetAddrInfo()` 观察值 |
|---|---|
| `PLC.AddrInfo_BECKHOFF_ADS` | `["", "DWORD", "1"]` |
| `PLC.AddrInfo_OMRON_EIP` | `["", "VALUE", "DINT", "0", "0", "1"]` |
| `PLC.AddrInfo_OMRON_FINS` | `["", "0", "1", "VALUE", "DM_WORD", "DWORD"]` |

`AddrInfo` 基类可实例化，默认 `SplitChar` 为英文逗号 `,`。

结论：地址模型在 .NET 10 下可加载并可安全创建。真实 PLC 地址解析仍需现场数据验证。

## 8. WPF 与 WinForms 兼容性

观察结果：

- `PLC.dll` 引用 `.NET Framework 4.0` 的 `System.Windows.Forms`。
- `TwinCAT.Ads.dll` 引用 `.NET Framework 2.0` 的 `System.Windows.Forms`。
- .NET 10 将旧引用解析到 `System.Windows.Forms, Version=10.0.0.0`。
- 在 x64 .NET 10 探针中实际创建了 `System.Windows.Forms.Form`。
- 在同一进程中实际创建了 WPF `System.Windows.Controls.Button`。
- WPF 程序集解析为 `PresentationFramework, Version=10.0.0.0`。

结论：当前 WPF 宿主使用的 `Microsoft.WindowsDesktop.App` 可以承载这些 DLL，本次未观察到 WPF/WinForms 类型冲突。

风险：

- `PLC.dll` 的异常处理路径会调用 `System.Windows.Forms.MessageBox.Show`。
- 如果在无人值守后台线程中触发异常，可能弹窗并阻塞插件。
- 接入 `DevicePlugin` 时应将调用隔离在后台线程，并补充超时和日志，避免仅依赖旧 DLL 的弹窗提示。

## 9. 可以直接使用的能力

在完整依赖、x64、WindowsDesktop 运行时条件下：

1. 加载 `PLC.dll`。
2. 枚举全部 54 个类型。
3. 使用 `BaseCom.CreateInstance` 创建 Beckhoff 实现。
4. 对 Beckhoff 实现调用有效键的 `SetParams`。
5. 创建基础 `AddrInfo` 和三个派生地址对象。
6. 读取默认地址模型。
7. 对未连接对象调用 `Close`。
8. 加载原生 `TcAdsDll.dll` 并识别关键 ADS 导出。

## 10. 无法加载的依赖

在本次完整依赖集合和 x64 环境中，**未发现因 .NET 10 运行时导致无法加载的程序集**。

已确认的“缺少依赖即失败”场景：

- 不提供 `TwinCAT.Ads.dll` 时，`PLC.BECKHOFF_ADS` 创建失败。
- 32 位宿主不能加载 x64 的 `TcAdsDll.dll`；该结论来自 PE 架构观察。

不应复制旧版 `mscorlib.dll`、`System.dll`、`System.Core.dll` 或 `System.Windows.Forms.dll` 来“补齐依赖”。这些引用由 .NET 10 WindowsDesktop 运行时统一解析。

## 11. 需要补充的 DLL

正式接入时必须随插件包提供：

1. `TwinCAT.Ads.dll`  
   版本 `2.0.10.0`，公钥标记 `180016cd49e5e8c3`。

2. `TcAdsDll.dll`  
   版本 `2.11.0.41`，必须是 **x64** 原生 DLL。

部署注意事项：

- 三个文件必须来自同一旧项目验证集，并锁定 SHA-256。
- 宿主必须固定 x64，不能启用 32 位优先。
- 原生 DLL 应放在确定的加载目录，或为 TwinCAT 程序集配置明确的 `DllImportResolver`。
- 目标现场还需要可用的 TwinCAT AMS Router 和正确路由配置，本次未验证。

## 12. 需要现场实测的功能

以下项目不能由反射加载代替：

1. `Connect()` 对真实 Beckhoff PLC 的连接。
2. AMS Net ID、AmsPort、Section 和本地绑定参数。
3. `Reconnect()` 在断线、Router 重启和 PLC 重启后的恢复。
4. Bool、Word、DWord、Real、String 的读取。
5. 上述类型的写入和 PLC 侧最终值。
6. 数组读写和长度边界。
7. Struct 读写、变量句柄创建和删除。
8. PLC 状态读取。
9. 已连接状态下的 `Close()` 和端口回收。
10. TwinCAT Router、许可证、防火墙、路由和权限。
11. 连续读写、超时、异常和并发访问。
12. 目标机是否具备正确的 Visual C++ 原生运行库和 ADS 环境。

## 13. 是否建议保留现有 PLC.dll

**建议：有条件保留。**

理由：

- 当前 x64 .NET 10 环境已经证明它可以加载。
- 托管依赖和原生依赖可以组成完整可运行集合。
- 安全 API `CreateInstance`、`SetParams`、地址对象和未连接 `Close` 已验证。
- 没有充分理由在验证阶段先重写一个未完成现场验证的通讯层。

保留方式：

- 作为迁移过渡基线，不扩大使用范围。
- 固定 DLL 版本、哈希、x64 架构和部署目录。
- 在 `DevicePlugin` 中增加隔离、超时、日志和取消。
- 完成现场通讯验证后再决定长期保留或替换。
- 若原厂提供支持 .NET 10 的 TwinCAT ADS 版本，应重新进行回归测试并优先升级。

