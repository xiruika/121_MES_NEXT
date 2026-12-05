# PLC 现场配置快照

> 取证日期：2026-12-05（Asia/Shanghai）  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 状态：静态配置快照，未连接 PLC，未验证生产 I/O。  
> 主要证据：`PLCCom.ini`、两个 BinaryFormatter `.dat`、`ComModule/*.cs`。

## 1. 网络与 PLC 类型

| 端口 | 运行节 | `PlcType` | 协议解释 | 远端端点 | 本地设置 | 探活 |
|---|---|---:|---|---|---|---|
| Signal | `PLCInfo_Com_Signal` | 2 | OMRON EtherNet/IP over TCP | `192.168.3.100:44818` | `192.168.3.161:8000`，`IsBindLocal=False` | 最多 3 次 ping，每次超时 3000 ms |
| MES | `PLCInfo_Com_Mes` | 2 | OMRON EtherNet/IP over TCP | `192.168.3.100:44818` | `192.168.3.161:8000`，`IsBindLocal=False` | 最多 3 次 ping，每次超时 3000 ms |

这里的 “MES 端口” 是旧程序对 PLC 的第二条通讯端点，用于 MES 相关数据交互；它不是 `MesParam.xml` 中的 MES HTTP 服务地址。

来源与判定：

- `MESAPP\bin\Debug\SysConfig\PLC\PLCCom.ini:1-25`，该文件为 GB18030/CP936。
- `PLC.dll` 的 `EPLCType` 将数值 `2` 定义为 `OMRON_EIP`。
- `EndPort.cs:330-333` 用 `PlcType.ToString()` 定位 `SysConfig\PLC\OMRON_EIP\ComUnit_*.dat`。
- 两个端口的 `IsBindLocal` 都是 `False`；因此 `LocalIP/LocalPort` 仅保留在配置中，旧客户端不会绑定它们。
- `PLCCom.ini` 还有 `[通讯测试端口]`（本地 `192.168.3.171:8001`），但未找到正式程序的加载引用，不能列为生产运行端口。

`PLCCom.ini` SHA-256：`B87C622A80DE726DA52A17C0C093D98E6ADA64F54389D84A383ED8AD32D65AB0`。

## 2. 通讯单元覆盖与启用状态

### 2.1 关键口径

源码共有 11 个 `ComUnit` 子类。现场两个 `.dat` 共保存 38 个实例：

- Signal 端口：30 个实例，30 个 `Enable=True`。
- MES 端口：8 个实例，8 个 `Enable=True`。
- 这些实例覆盖 9 个不同的类。
- 代码中另有两个类没有任何现场实例：`ComUnit_UnloadReport`、`ComUnit_CompRemoval`。

因此，“现场 9 个通讯单元”在类维度成立；“Signal 30 个 + MES 8 个”是对象实例维度，两者不可混用。

| 类目录序号 | `ComUnit` 类 | 属性声明端口 | 现场实例数 | 状态 |
|---:|---|---|---:|---|
| 0 | `ComUnit_AcqSignal` | Signal | 1 | 已配置、`Enable=True` |
| 1 | `ComUnit_HeartBeat` | Signal | 1 | 已配置、`Enable=True` |
| 2 | `ComUnit_ScanSignal` | Signal | 18 | 已配置、`Enable=True` |
| 3 | `ComUnit_LimitVerify` | Signal | 1 | 已配置、`Enable=True`，但触发地址为空 |
| 4 | `ComUnit_EquipState` | MES | 1 | 已配置、`Enable=True` |
| 5 | `ComUnit_ReadMData` | MES | 6 | 已配置、`Enable=True` |
| 6 | `ComUnit_CodeReplace` | MES | 1 | 已配置、`Enable=True` |
| 7 | `ComUnit_CompInstall` | Signal | 8 | 已配置、`Enable=True` |
| 8 | `ComUnit_UnloadReport` | Signal | 0 | 源码存在，现场未配置 |
| 9 | `ComUnit_CompRemoval` | Signal | 0 | 源码存在，现场未配置 |
| 10 | `ComUnit_ObtainProcPar` | Signal | 1 | 已配置、`Enable=True`，但全局功能门控关闭 |

`ComUnitAttribute.Order` 只是类工厂的识别序号，例如 `ComUnit_HeartBeat.cs:13` 为 1、`ComUnit_AcqSignal.cs:16` 为 0；它不是实例实际执行顺序。

### 2.2 Signal 端口实际执行顺序

旧程序从 `ComUnit_Com_Signal.dat` 反序列化列表，`EndPort_Signal.Execute` 按 `ComUnits[i]` 的列表下标顺序逐个执行（`EndPort_Signal.cs:129-135`）。因此下表就是 Signal 线程内的实际顺序。

| 顺序 | 类型 | `CurName` | `Enable` | 现场可达性说明 |
|---:|---|---|---|---|
| 0 | `ComUnit_HeartBeat` | 心跳信号 | True | 正常 |
| 1 | `ComUnit_AcqSignal` | 基恩士扫码枪触发 | True | 正常 |
| 2 | `ComUnit_ScanSignal` | 负极料卷1扫码信号 | True | 正常 |
| 3 | `ComUnit_ScanSignal` | 负极料卷2扫码信号 | True | 正常 |
| 4 | `ComUnit_ScanSignal` | 负极工单扫码信号 | True | 只使用上料扫码分支，下料地址为空 |
| 5 | `ComUnit_ScanSignal` | 正极料卷1扫码信号 | True | 正常 |
| 6 | `ComUnit_ScanSignal` | 正极料卷2扫码信号 | True | 正常 |
| 7 | `ComUnit_ScanSignal` | 正极工单扫码信号 | True | 只使用上料扫码分支，下料地址为空 |
| 8 | `ComUnit_ScanSignal` | C隔膜1扫码信号 | True | 正常 |
| 9 | `ComUnit_ScanSignal` | C隔膜2扫码信号 | True | 正常 |
| 10 | `ComUnit_ScanSignal` | C蓝胶1扫码信号 | True | 正常 |
| 11 | `ComUnit_ScanSignal` | C蓝胶2扫码信号 | True | 正常 |
| 12 | `ComUnit_ScanSignal` | D隔膜1扫码信号 | True | 正常 |
| 13 | `ComUnit_ScanSignal` | D隔膜2扫码信号 | True | 正常 |
| 14 | `ComUnit_ScanSignal` | D蓝胶1扫码信号 | True | 正常 |
| 15 | `ComUnit_ScanSignal` | D蓝胶2扫码信号 | True | 正常 |
| 16 | `ComUnit_ScanSignal` | E隔膜1扫码信号 | True | 正常 |
| 17 | `ComUnit_ScanSignal` | E隔膜2扫码信号 | True | 正常 |
| 18 | `ComUnit_ScanSignal` | E蓝胶1扫码信号 | True | 正常 |
| 19 | `ComUnit_ScanSignal` | E蓝胶2扫码信号 | True | 正常 |
| 20 | `ComUnit_LimitVerify` | 权限校验 | True | 触发校验、触发注销地址均为空，执行分支被跳过 |
| 21 | `ComUnit_CompInstall` | 正极极耳裁切模具上下机 | True | 正常 |
| 22 | `ComUnit_CompInstall` | 正极极片裁断模具上下机 | True | 正常 |
| 23 | `ComUnit_CompInstall` | 负极极耳裁切模具上下机 | True | 正常 |
| 24 | `ComUnit_CompInstall` | 负极极片裁断模具上下机 | True | 正常 |
| 25 | `ComUnit_CompInstall` | C隔膜热切刀上下机 | True | 正常 |
| 26 | `ComUnit_CompInstall` | D隔膜热切刀上下机 | True | 正常 |
| 27 | `ComUnit_CompInstall` | E隔膜热切刀上下机 | True | 正常 |
| 28 | `ComUnit_CompInstall` | 二维码切刀上下机 | True | 正常 |
| 29 | `ComUnit_ObtainProcPar` | 设备参数下发 | True | `SysParam.Enable_ObtainParam=False`，不进入下发队列 |

### 2.3 MES 端口实际执行顺序

同理，`EndPort_Mes.Execute` 按 `ComUnit_Com_Mes.dat` 中的列表顺序执行（`EndPort_Mes.cs:131-137`）。

| 顺序 | 类型 | `CurName` | `Enable` | 现场可达性说明 |
|---:|---|---|---|---|
| 0 | `ComUnit_ReadMData` | 正极料卷数据 | True | 正常 |
| 1 | `ComUnit_ReadMData` | 负极料卷数据 | True | 正常 |
| 2 | `ComUnit_ReadMData` | C工位电芯数据 | True | 正常 |
| 3 | `ComUnit_ReadMData` | D工位电芯数据 | True | 正常 |
| 4 | `ComUnit_ReadMData` | E工位电芯数据 | True | 正常 |
| 5 | `ComUnit_ReadMData` | 整机踢废数据 | True | 正常 |
| 6 | `ComUnit_CodeReplace` | 电芯码读取替换 | True | 正常 |
| 7 | `ComUnit_EquipState` | 设备状态读取 | True | 正常 |

Signal 与 MES 各自运行独立监控线程。各自端口内部顺序确定；两个线程之间的全局先后由线程调度决定，不能假定固定的跨端口交错顺序。

## 3. 地址表示与统计

以下表格从 `.dat` 的 `LabelList` 按原顺序展开：

- `[a..b]` 表示对每个整数下标各有一个 PLC 标签。
- `R`：PLC 读入，`W`：向 PLC 写出，`R/W`：既有读取，也有复位、清空或周期清零等代码可达写出。
- 未特别标为 `S` 的叶子标签均为 `DataType=DINT`、`StorageType=VALUE`。
- `S` 表示 `DataType=STRING`、`StorageType=CHAR`。
- 所有地址的 `SplitChar` 均为逗号 `,`。

统计结果：

| 范围 | 唯一叶子标签数 | 说明 |
|---|---:|---|
| Signal `.dat` | 256 | 1 个心跳、1 个 Acq、18 个 Scan、1 个 Limit、8 个 CompInstall、1 个 Obtain |
| MES `.dat` | 323 | 6 个 ReadMData、1 个 CodeReplace、1 个 EquipState |
| 合计 | 579 | 两端口之间无重复标签 |
| 方向为 `R` | 364 | 只读数据/状态 |
| 方向为 `W` | 133 | 只写结果/数据 |
| 方向为 `R/W` | 82 | 读取后复位、成功清空或周期清零的标签 |

文档内全部地址范围反向展开后与旧 `.dat` 自动比对的结果为：旧配置 579 个、文档 579 个、遗漏 0 个、额外 0 个。

这里的标签是 OMRON EIP 符号名，不是已确认的 CIO/DM 物理偏移。PLC 变量表本身未包含在旧项目中，因此物理变量定义仍为待确认项。

## 4. Signal 端口地址

### 4.1 心跳、Acq、权限校验、参数下发

| 顺序/实例 | 属性 | 地址 | 方向 |
|---|---|---|---|
| 0 心跳信号 | `Address_Send` | `GXL_D.CCD1[29]` | W |
| 1 基恩士扫码枪触发 | `Address_Acq` | `GXL_D.CCD1[0]` | R/W |
| 1 基恩士扫码枪触发 | `Address_Result` | `GXL_D.CCD1[30]` | W |
| 1 基恩士扫码枪触发 | `Address_Data` | `S GXL_D.S0` | W |
| 20 权限校验 | `Address_Verify` | 空 | 不读 |
| 20 权限校验 | `Address_Logout` | 空 | 不读 |
| 20 权限校验 | `Address_UserID` | `S ZJ_MESCode[0]` | R |
| 20 权限校验 | `Address_Result` | `ZJ_MES[20]` | W |
| 20 权限校验 | `Address_Limit` | `ZJ_MES[21]` | W |
| 20 权限校验 | `Address_UserName` | `S ZJ_MESCode[1]` | W |

顺序 20 的 `IsSendResult=False`、`IsSendLimit=False`、`IsSendUserName=True`、`ID_MaxLength=20`。由于两个触发地址为空，当前配置不会执行其 `Execute` 有效分支。

顺序 29 为一次性向 10 个 `DINT/VALUE` 标签写入同一参数数组，配置元数据为 `AddressType=0`、`LabelIndex=0`、`LabelLength=1`、单组 10 个标签：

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

该单元只有 `Write`，没有 `Execute` 读取。其当前参数长度与地址数量不一致，详见 `PlcProtocolSnapshot.md`。

### 4.2 `ComUnit_ScanSignal` 的 18 个实例

以下实例共同配置：`IsReset=True`、`FoolProofTime=5000`。`ScanType` 括号内为枚举值。

| 顺序 | 实例 | 类型/设备号 | `CodeLength` | 读/复位地址 | 写地址 |
|---:|---|---|---:|---|---|
| 2 | 负极料卷1 | `CatCoil(1)` / 0 | 18 | `AMQ_MES[0] R/W; AMQ_MES[5] R/W; S AMQ_MESCode[5] R; AMQ_MES[6] R` | `AMQ_MES[100] W; S AMQ_MESCode[50] W; AMQ_MES[101] W; AMQ_MES[105] W` |
| 3 | 负极料卷2 | `CatCoil2(14)` / 0 | 18 | `AMQ_MES[10] R/W; AMQ_MES[15] R/W; S AMQ_MESCode[6] R; AMQ_MES[16] R` | `AMQ_MES[110] W; S AMQ_MESCode[51] W; AMQ_MES[111] W; AMQ_MES[115] W` |
| 4 | 负极工单 | `CatOrder(9)` / 0 | 5 | `AMQ_MES[40] R/W` | `AMQ_MES[140] W; S AMQ_MESCode[54] W` |
| 5 | 正极料卷1 | `AnoCoil(0)` / 0 | 18 | `BMQ_MES[0] R/W; BMQ_MES[5] R/W; S BMQ_MESCode[5] R; BMQ_MES[6] R` | `BMQ_MES[100] W; S BMQ_MESCode[50] W; BMQ_MES[101] W; BMQ_MES[105] W` |
| 6 | 正极料卷2 | `AnoCoil2(13)` / 0 | 18 | `BMQ_MES[10] R/W; BMQ_MES[15] R/W; S BMQ_MESCode[6] R; BMQ_MES[16] R` | `BMQ_MES[110] W; S BMQ_MESCode[51] W; BMQ_MES[111] W; BMQ_MES[115] W` |
| 7 | 正极工单 | `AnoOrder(8)` / 0 | 5 | `BMQ_MES[40] R/W` | `BMQ_MES[140] W; S BMQ_MESCode[54] W` |
| 8 | C隔膜1 | `C_Sepa(2)` / 1 | 15 | `CDP_MES[0] R/W; CDP_MES[5] R/W; S CDP_MESCode[5] R; CDP_MES[6] R` | `CDP_MES[100] W; S CDP_MESCode[50] W; CDP_MES[101] W; CDP_MES[105] W` |
| 9 | C隔膜2 | `C_Sepa2(15)` / 1 | 15 | `CDP_MES[10] R/W; CDP_MES[15] R/W; S CDP_MESCode[6] R; CDP_MES[16] R` | `CDP_MES[110] W; S CDP_MESCode[51] W; CDP_MES[111] W; CDP_MES[115] W` |
| 10 | C蓝胶1 | `C_Tape(5)` / 1 | 26 | `CDP_MES[20] R/W; CDP_MES[25] R/W; S CDP_MESCode[7] R; CDP_MES[26] R` | `CDP_MES[120] W; S CDP_MESCode[52] W; CDP_MES[121] W; CDP_MES[125] W` |
| 11 | C蓝胶2 | `C_Tape2(10)` / 1 | 26 | `CDP_MES[30] R/W; CDP_MES[35] R/W; S CDP_MESCode[8] R; CDP_MES[36] R` | `CDP_MES[130] W; S CDP_MESCode[53] W; CDP_MES[131] W; CDP_MES[135] W` |
| 12 | D隔膜1 | `D_Sepa(3)` / 1 | 15 | `DDP_MES[0] R/W; DDP_MES[5] R/W; S DDP_MESCode[5] R; DDP_MES[6] R` | `DDP_MES[100] W; S DDP_MESCode[50] W; DDP_MES[101] W; DDP_MES[105] W` |
| 13 | D隔膜2 | `D_Sepa2(16)` / 1 | 15 | `DDP_MES[10] R/W; DDP_MES[15] R/W; S DDP_MESCode[6] R; DDP_MES[16] R` | `DDP_MES[110] W; S DDP_MESCode[51] W; DDP_MES[111] W; DDP_MES[115] W` |
| 14 | D蓝胶1 | `D_Tape(6)` / 1 | 26 | `DDP_MES[20] R/W; DDP_MES[25] R/W; S DDP_MESCode[7] R; DDP_MES[26] R` | `DDP_MES[120] W; S DDP_MESCode[52] W; DDP_MES[121] W; DDP_MES[125] W` |
| 15 | D蓝胶2 | `D_Tape2(11)` / 1 | 26 | `DDP_MES[30] R/W; DDP_MES[35] R/W; S DDP_MESCode[8] R; DDP_MES[36] R` | `DDP_MES[130] W; S DDP_MESCode[53] W; DDP_MES[131] W; DDP_MES[135] W` |
| 16 | E隔膜1 | `E_Sepa(4)` / 1 | 15 | `EDP_MES[0] R/W; EDP_MES[5] R/W; S EDP_MESCode[5] R; EDP_MES[6] R` | `EDP_MES[100] W; S EDP_MESCode[50] W; EDP_MES[101] W; EDP_MES[105] W` |
| 17 | E隔膜2 | `E_Sepa2(17)` / 1 | 15 | `EDP_MES[10] R/W; EDP_MES[15] R/W; S EDP_MESCode[6] R; EDP_MES[16] R` | `EDP_MES[110] W; S EDP_MESCode[51] W; EDP_MES[111] W; EDP_MES[115] W` |
| 18 | E蓝胶1 | `E_Tape(7)` / 1 | 26 | `EDP_MES[20] R/W; EDP_MES[25] R/W; S EDP_MESCode[7] R; EDP_MES[26] R` | `EDP_MES[120] W; S EDP_MESCode[52] W; EDP_MES[121] W; EDP_MES[125] W` |
| 19 | E蓝胶2 | `E_Tape2(12)` / 1 | 26 | `EDP_MES[30] R/W; EDP_MES[35] R/W; S EDP_MESCode[8] R; EDP_MES[36] R` | `EDP_MES[130] W; S EDP_MESCode[53] W; EDP_MES[131] W; EDP_MES[135] W` |

顺序 4、7 的以下地址槽长度均为 1、标签为空，因此没有列作有效地址：`Address_Unload`、`Address_UnloadCode`、`Address_UnloadQty`、`Address_Qty`、`Address_UnloadResult`。

### 4.3 `ComUnit_CompInstall` 的 8 个实例

以下实例共同配置：`IsReset=True`、`FoolProofTime=5000`、`CodeLength=5`、`IsSendInstallResult=True`、`IsSendCode=True`、`IsSendQty=True`、`IsSendRemovalResult=True`。

| 顺序 | 实例 | 类型/设备号 | 读/复位地址 | 写地址 |
|---:|---|---|---|---|
| 21 | 正极极耳裁切模具上下机 | `AnoTabCut(-2)` / 0 | `BMQ_MES[20] R/W; BMQ_MES[21] R/W; S BMQ_MESCode[2] R/W*; BMQ_MES[25] R/W; S BMQ_MESCode[7] R; BMQ_MES[27] R; BMQ_MES[26] R/W*` | `BMQ_MES[120] W; S BMQ_MESCode[52] W; BMQ_MES[121] W; BMQ_MES[122] W; BMQ_MES[123] W; BMQ_MES[125] W` |
| 22 | 正极极片裁断模具上下机 | `AnoElecCut(-3)` / 0 | `BMQ_MES[30] R/W; BMQ_MES[31] R/W; S BMQ_MESCode[3] R/W*; BMQ_MES[35] R/W; S BMQ_MESCode[8] R; BMQ_MES[37] R; BMQ_MES[36] R/W*` | `BMQ_MES[130] W; S BMQ_MESCode[53] W; BMQ_MES[131] W; BMQ_MES[132] W; BMQ_MES[133] W; BMQ_MES[135] W` |
| 23 | 负极极耳裁切模具上下机 | `CatTabCut(-4)` / 0 | `AMQ_MES[20] R/W; AMQ_MES[21] R/W; S AMQ_MESCode[2] R/W*; AMQ_MES[25] R/W; S AMQ_MESCode[7] R; AMQ_MES[27] R; AMQ_MES[26] R/W*` | `AMQ_MES[120] W; S AMQ_MESCode[52] W; AMQ_MES[121] W; AMQ_MES[122] W; AMQ_MES[123] W; AMQ_MES[125] W` |
| 24 | 负极极片裁断模具上下机 | `CatElecCut(-5)` / 0 | `AMQ_MES[30] R/W; AMQ_MES[31] R/W; S AMQ_MESCode[3] R/W*; AMQ_MES[35] R/W; S AMQ_MESCode[8] R; AMQ_MES[37] R; AMQ_MES[36] R/W*` | `AMQ_MES[130] W; S AMQ_MESCode[53] W; AMQ_MES[131] W; AMQ_MES[132] W; AMQ_MES[133] W; AMQ_MES[135] W` |
| 25 | C隔膜热切刀上下机 | `C_SepaCut(-6)` / 1 | `CDP_MES[40] R/W; CDP_MES[41] R/W; S CDP_MESCode[4] R/W*; CDP_MES[45] R/W; S CDP_MESCode[9] R; CDP_MES[47] R; CDP_MES[46] R/W*` | `CDP_MES[140] W; S CDP_MESCode[54] W; CDP_MES[141] W; CDP_MES[142] W; CDP_MES[143] W; CDP_MES[145] W` |
| 26 | D隔膜热切刀上下机 | `D_SepaCut(-7)` / 1 | `DDP_MES[40] R/W; DDP_MES[41] R/W; S DDP_MESCode[4] R/W*; DDP_MES[45] R/W; S DDP_MESCode[9] R; DDP_MES[47] R; DDP_MES[46] R/W*` | `DDP_MES[140] W; S DDP_MESCode[54] W; DDP_MES[141] W; DDP_MES[142] W; DDP_MES[143] W; DDP_MES[145] W` |
| 27 | E隔膜热切刀上下机 | `E_SepaCut(-8)` / 1 | `EDP_MES[40] R/W; EDP_MES[41] R/W; S EDP_MESCode[4] R/W*; EDP_MES[45] R/W; S EDP_MESCode[9] R; EDP_MES[47] R; EDP_MES[46] R/W*` | `EDP_MES[140] W; S EDP_MESCode[54] W; EDP_MES[141] W; EDP_MES[142] W; EDP_MES[143] W; EDP_MES[145] W` |
| 28 | 二维码切刀上下机 | `CodeTapeCut(-9)` / 1 | `EDP_MES[200] R/W; EDP_MES[201] R/W; S EDP_MESCode[40] R/W*; EDP_MES[205] R/W; S EDP_MESCode[45] R; EDP_MES[207] R; EDP_MES[206] R/W*` | `EDP_MES[250] W; S EDP_MESCode[90] W; EDP_MES[251] W; EDP_MES[252] W; EDP_MES[253] W; EDP_MES[255] W` |

其中 `Address_MaxQty`、`Address_AlertQty`、`Address_UsedQty` 的源码注释写成 `PLC->MES`，但 `ComUnit_CompInstall.Write` 第 447、460、473 行实际把它们写到 PLC。上表按可执行代码标为 W，协议实现应保留该实际方向并继续标为待业务确认。

`*` 表示条件写：`Address_ComponentCode` 在成功上机回写后会被写为空字符串（`ComUnit_CompInstall.cs:524-527`）；`Address_RemovalQty` 在工装使用跟踪开启并到达 3600 秒周期时会写 `0`（`ComUnit_CompInstall.cs:391-407`）。

## 5. MES 端口地址

### 5.1 `ComUnit_ReadMData`

这些实例共同配置 `IsReset=True`。`Addr_TriggerReadData` 读到整数 1 后，数据读取完成时写复位值 `2`，不是 `0`。

| 顺序 | 实例 | `DataType` | 触发地址 | 整数数组 | 字符串数组 |
|---:|---|---|---|---|---|
| 0 | 正极料卷数据 | `Coil(0)` | `BMQ_MESData.D_Data[0] R/W` | `BMQ_MESData.D_Data[1..24] R`；AT2/LI1/LL24 | `S BMQ_MESData.S_Data[0..7] R`；AT2/LI0/LL8 |
| 1 | 负极料卷数据 | `Coil(0)` | `AMQ_MESData.D_Data[0] R/W` | `AMQ_MESData.D_Data[1..24] R`；AT2/LI1/LL24 | `S AMQ_MESData.S_Data[0..7] R`；AT2/LI0/LL8 |
| 2 | C工位电芯数据 | `Battery(1)` | `CDP_MESData.D_Data[0] R/W` | `CDP_MESData.D_Data[1..40]`、`CDP_MESData.D_Data[41..62]`，均 R；AT2/LI1/LL62 | `S CDP_MESData.S_Data[0..9] R`；AT2/LI0/LL10 |
| 3 | D工位电芯数据 | `Battery(1)` | `DDP_MESData.D_Data[0] R/W` | `DDP_MESData.D_Data[1..40]`、`DDP_MESData.D_Data[41..62]`，均 R；AT2/LI1/LL62 | `S DDP_MESData.S_Data[0..9] R`；AT2/LI0/LL10 |
| 4 | E工位电芯数据 | `Battery(1)` | `EDP_MESData.D_Data[0] R/W` | `EDP_MESData.D_Data[1..40]`、`EDP_MESData.D_Data[41..62]`，均 R；AT2/LI1/LL62 | `S EDP_MESData.S_Data[0..9] R`；AT2/LI0/LL10 |
| 5 | 整机踢废数据 | `Exclude(2)` | `ZJ_MESData_NG.D_Data[0] R/W` | `ZJ_MESData_NG.D_Data[1..4] R`；AT2/LI1/LL4 | `S ZJ_MESData_NG.S_Data[0..4] R`；AT2/LI0/LL5 |

`D_Data` 的分组被保存为多个 `string[]`：例如电芯数据第一组是 `[1..40]`，第二组是 `[41..62]`，客户端按组顺序读取。`AT/LI/LL` 分别表示原 `.dat` 中的 `AddressType/LabelIndex/LabelLength`。

### 5.2 `ComUnit_CodeReplace`

该实例 `IsReset=True`。

| 属性 | 地址 | 类型/方向 | AT/LI/LL |
|---|---|---|---|
| `Addr_TriggerReadData` | `GXL_D.CCD1[4]` | DINT，R/W，复位值 0 | 1/0/1 |
| `Addr_ReadCodeData` | `S GXL_D.S1` | STRING，R | 1/0/1 |
| `Addr_ReadNumData` | `S GXL_D.S2` | STRING，R | 1/0/1 |
| `Addr_CodeScanTime` | `S GXL_MES_DianXinData.S_Data[8]` | STRING，R | 1/0/1 |
| `Addr_MaterialCode` | `S GXL_MES_DianXinData.S_Data[1..7]` | STRING，R | 2/1/7 |
| `Addr_MaterialUseQty` | `GXL_MES_DianXinData.D_Data[0..6]` | DINT，R | 2/0/7 |
| `Addr_MaterialUseUp` | `GXL_MES_DianXinData.D_Data[7..13]` | DINT，R | 2/7/7 |
| `Addr_BatteryNGType` | `GXL_MES_DianXinData.D_Data[14]` | DINT，R | 1/0/1 |
| `Addr_ReadFinish` | `GXL_D.CCD1[34]` | DINT，W | 1/0/1 |

### 5.3 `ComUnit_EquipState`

| 属性 | 地址 | 类型/方向 |
|---|---|---|
| `Addr_EquipState` | `ZJ_MES_SBZTShangBao[0]` | DINT，R |

## 6. 未配置类与空槽

- `ComUnit_UnloadReport`：源码声明 `Address_Unload`、`Address_Code`、`Address_Qty`、`Address_FeedType`、`Address_UnloadResult`，现场无实例、无地址。
- `ComUnit_CompRemoval`：源码声明 `Address_Removal`、`Address_Code`、`Address_State`、`Address_FeedType`、`Address_RemovalResult`，现场无实例、无地址。
- `ComUnit_LimitVerify`：`Address_Verify`、`Address_Logout` 为空；`Address_UserID`、`Address_Result`、`Address_Limit`、`Address_UserName` 有值，但由于没有入口触发，不能把该完整权限流程写成“现场运行中”。
- `ComUnit_ScanSignal` 顺序 4、7：五个下料相关地址槽为空。
- `ComUnit_ObtainProcPar`：10 个地址有值，但总门控关闭，且源码下发数组只有 7 个值。

未配置类的源码地址槽如下，仅说明代码能力，不代表现场 PLC 标签：

| 类 | 源码地址槽 | 代码方向 |
|---|---|---|
| `ComUnit_UnloadReport` | `Address_Unload` | R/W，读 1 后复位 0 |
| `ComUnit_UnloadReport` | `Address_Code` | R |
| `ComUnit_UnloadReport` | `Address_Qty` | R |
| `ComUnit_UnloadReport` | `Address_FeedType` | R |
| `ComUnit_UnloadReport` | `Address_UnloadResult` | W |
| `ComUnit_CompRemoval` | `Address_Removal` | R/W，读 1 后复位 0 |
| `ComUnit_CompRemoval` | `Address_Code` | R |
| `ComUnit_CompRemoval` | `Address_State` | R |
| `ComUnit_CompRemoval` | `Address_FeedType` | R |
| `ComUnit_CompRemoval` | `Address_RemovalResult` | W |

## 7. 地址完整性结论

- `ComUnit_Com_Signal.dat` SHA-256：`0394601CC4397D17FF785D8E8EE0E6538A8723BE8B589D09275A69A40F7F0B32`
- `ComUnit_Com_Mes.dat` SHA-256：`0F9BF6339F6D2B5FBFCBE12D41D444A4ACFBD1D442357A85F89E44E774DF0858`
- 两个文件在 .NET Framework 4.8 环境中成功、只读反序列化为 `List<ComUnit>`。
- 表内范围展开后共 579 个唯一叶子标签，与程序实际执行路径的分组计数一致。
- 未取得 PLC 工程符号表或 EIP 变量物理映射；因此符号名到 PLC 内部地址的手工核对仍需现场工程提供，状态为“待确认”。
