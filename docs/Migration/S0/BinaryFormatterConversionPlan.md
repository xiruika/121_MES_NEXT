# BinaryFormatter 一次性转换设计

> 结论：旧运行环境可运行，已在 Windows PowerShell 5.1 / .NET Framework 4.8 中完成两个 `.dat` 的只读反序列化验证。  
> 本次未生成 JSON 配置；以下为后续正式转换程序的设计与验收条件。  
> 禁止在新 .NET 10 进程中启用 BinaryFormatter，也禁止用猜测数据代替无法读取的字段。

## 1. 环境判定

| 检查项 | 结果 | 证据 |
|---|---|---|
| 操作系统 | Windows 10.0.19045 | 当前环境 |
| .NET Framework | 4.8，Release `533325`，版本 `4.8.09037` | `HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full` |
| Windows PowerShell | 5.1.19041.7725 | `powershell.exe` |
| CLR | 4.0.30319.42000 | 同上 |
| 旧项目目标框架 | 全部相关项目 `v4.8` | `ComModule.csproj`、`DataSet.csproj`、`Enity.csproj`、`MESAPP.csproj` 等 |
| 旧程序集 | 可加载 | `MESAPP\Resources\Project` 与 `MESAPP\Resources\Import` |
| 目标 `.dat` | 可反序列化 | 两文件均成功读取为 `List<ComModule.ComUnit>` |

验证结果：

- Signal：30 个对象，覆盖 6 个类，全部 `Enable=True`。
- MES：8 个对象，覆盖 3 个类，全部 `Enable=True`。
- 两文件合计 38 个对象、9 个不同 `ComUnit` 类。
- 所有 `AddrInfo_OMRON_EIP` 字段可读取。
- 两个文件的 SHA-256 与 [LegacyConfigInventory.md](LegacyConfigInventory.md) 一致。

因此不存在“旧环境不可运行”的阻塞。当前仍不直接生成 JSON，因为本任务只要求取证和转换设计。

## 2. 输入与固定基线

转换器只接受下列两个明确路径，不接受旧项目根目录作为批量输入：

```text
C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922\MESAPP\bin\Debug\SysConfig\PLC\OMRON_EIP\ComUnit_Com_Signal.dat
C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922\MESAPP\bin\Debug\SysConfig\PLC\OMRON_EIP\ComUnit_Com_Mes.dat
```

预期 SHA-256：

```text
Signal  0394601CC4397D17FF785D8E8EE0E6538A8723BE8B589D09275A69A40F7F0B32
MES     0F9BF6339F6D2B5FBFCBE12D41D444A4ACFBD1D442357A85F89E44E774DF0858
```

转换前任何哈希不一致都停止，不尝试“尽量解析”。

## 3. 运行环境与依赖

### 3.1 必须使用的运行时

- Windows PowerShell 5.1 或独立 .NET Framework 4.8 控制台程序。
- 不放入 .NET 10 项目。
- 不通过 `AppContext.SetSwitch`、兼容包、`Microsoft.Runtime.Serialization.Formatters` 或其他方式在 .NET 10 重新启用 BinaryFormatter。

### 3.2 依赖程序集

建议从旧交付目录的独立探测路径加载：

```text
MESAPP\Resources\Project\ComModule.dll
MESAPP\Resources\Project\DataSet.dll
MESAPP\Resources\Project\Enity.dll
MESAPP\Resources\Project\MesMoudle.dll
MESAPP\Resources\Project\LogModule.dll
MESAPP\Resources\Import\CustomControl.dll
MESAPP\Resources\Import\ComControl.dll
MESAPP\Resources\Import\MYSocket.dll
MESAPP\Resources\Import\MysqlMoudle.dll
MESAPP\Resources\Import\PLC.dll
MESAPP\Resources\Import\Newtonsoft.Json.dll
```

已验证的关键程序集哈希：

| 程序集 | SHA-256 |
|---|---|
| `ComModule.dll` | `9E92A214D6D28667F0045B548E62EFD5B9EA21A87CE32EDD96F67B36530E7A10` |
| `DataSet.dll` | `5EAEDCBD1CA406B627CA391405702340867C073147B7BD39FA6541338FC6833D` |
| `Enity.dll` | `E820A86A54F9B2FA812F87A69EB2770E7F40DEC740A4A92F7F776ECFAF0E4AB5` |
| `MesMoudle.dll` | `A4B692DA7FEEE24F0E9AFFC76ABCCB0EB188E6CDB9ED871A7AD91A8713B8C8E7` |
| `LogModule.dll` | `3994E240CDC0BE365B7EC2C6F5800E90B64664B4AA4272580EE04C203083BC5D` |

必须使用与 `.dat` 类型签名匹配的旧程序集；不能用仅“同名”的新版本静默替换。正式转换器还应记录 `AssemblyName.FullName`。

## 4. 安全设计

BinaryFormatter 会实例化序列化流声明的类型，只应对已确认哈希的本地可信快照使用。一次性转换程序必须：

1. 校验 `.dat` 路径在明确的两个白名单内。
2. 校验 SHA-256。
3. 加载固定目录中的固定程序集。
4. 在 `SerializationBinder` 中建立类型白名单，只允许：
   - `ComModule.ComUnit*` 已知的 11 个类型；
   - `PLC.AddrInfo_OMRON_EIP` 及其必要值类型；
   - `System.Collections.Generic.List`、数组、字符串、整数、布尔值等反序列化必需的基础类型。
5. 对未知类型立即失败并保存错误日志，不做回退。
6. 不以管理员权限运行，不连接 PLC，不启动 `MESAPP.exe`。
7. 不写回旧项目目录。

如果白名单因复杂泛型导致无法稳定实现，可以选择连接隔离、只读挂载、一次性进程和固定哈希等补偿措施，但必须记录为该约束，不能悄悄改用不安全的自定义 binder。

## 5. 转换流程

### 5.1 读取

```text
FileMode.Open
FileAccess.Read
FileShare.Read
```

只执行 `BinaryFormatter.Deserialize(stream)`，不调用旧代码的 `SaveBinary`、配置窗体或端点执行逻辑。

### 5.2 类型和计数校验

Signal 校验：

- `List<ComUnit>` 数量为 30。
- 类名及数量：

```text
ComUnit_HeartBeat      1
ComUnit_AcqSignal      1
ComUnit_ScanSignal    18
ComUnit_LimitVerify    1
ComUnit_CompInstall    8
ComUnit_ObtainProcPar  1
```

MES 校验：

```text
ComUnit_ReadMData      6
ComUnit_CodeReplace    1
ComUnit_EquipState     1
```

任何数量、命名空间、程序集或对象类型与预期不一致时，整个文件转换失败。

### 5.3 对象导出

每个实例导出：

- 端口名和原始列表索引。
- 序列化 `CurName`。
- 序列化 `Enable`。
- 运行时类型全名。
- 所有标量业务属性的原值。
- 所有 `AddrInfo` 属性槽及其是否为空。
- `AddrInfo` 的 `AddrLabel`、`SplitChar`、`StorageType`、`DataType`、`AddressType`、`LabelIndex`、`LabelLength`。
- 原始嵌套 `LabelList`，保留外层分组和内层顺序。
- 展开后的叶子标签列表，仅用于核对，不覆盖原始分组。

### 5.4 方向标注

旧 `.dat` 不保存“PLC 读/写”方向，方向由 `ComUnit` 执行代码决定。转换器可用固定、可审查的映射附加：

```text
R  = Execute() 中读取
W  = Write()/Execute() 中写出
RW = 读到触发后写复位值，或既有读取又有条件写出
```

方向映射必须带源码行号；不得仅按中文属性名推断。已发现的注释方向冲突见 [PlcProtocolSnapshot.md](PlcProtocolSnapshot.md) 第 9.2 节。

## 6. 输出模型

建议每次运行输出一个 JSON 文件和一个 manifest，均在**新仓库**的导出目录中，旧项目保持只读。

```json
{
  "schemaVersion": 1,
  "source": {
    "path": "...",
    "sha256": "...",
    "length": 40749,
    "legacyRoot": "...",
    "convertedAt": "2026-12-05T00:00:00+08:00",
    "runtime": ".NET Framework 4.8"
  },
  "port": "Com_Signal",
  "unitCount": 30,
  "units": [
    {
      "order": 0,
      "type": "ComModule.ComUnit_HeartBeat",
      "curName": "心跳信号",
      "enable": true,
      "settings": {
        "CycleTime": 250
      },
      "addressSlots": [
        {
          "property": "Address_Send",
          "direction": "W",
          "directionEvidence": "ComModule/ComUnit_HeartBeat.cs:45-55",
          "isNull": false,
          "addrLabel": "GXL_D.CCD1[29]",
          "dataType": "DINT",
          "storageType": "VALUE",
          "addressType": 1,
          "labelIndex": 0,
          "labelLength": 1,
          "splitChar": ",",
          "labelGroups": [
            ["GXL_D.CCD1[29]"]
          ],
          "expandedLabels": [
            "GXL_D.CCD1[29]"
          ]
        }
      ]
    }
  ]
}
```

约束：

- `labelGroups` 必须保留序列化结构，不能只留展开后的数组。
- `expandedLabels` 只做展平核对，不能改变写入顺序。
- `AddressType` 保留为整数；没有正式枚举依据时不要给它虚构名称。
- JSON 使用 UTF-8、固定换行、稳定对象顺序，便于 diff。
- 不在 JSON 中写入 MES 密码、用户名凭据或本任务未要求导出的敏感值。

## 7. 校验与失败条件

转换成功必须同时满足：

1. 两文件 SHA-256 与基线一致。
2. 反序列化对象数分别为 30/8。
3. 类分布与第 5.2 节一致。
4. 所有 `AddrInfo` 均能读取，不出现字段访问异常。
5. 展开后的叶子标签分别为 256/323，合计 579。
6. 两文件合计 579 个唯一标签，重复数为 0。
7. JSON 重新读取后，对象数、类分布、原始 `labelGroups`、`labelIndex`、`labelLength` 和展开标签数量全部一致。
8. 不产生旧项目文件的时间戳或哈希变化。

立即失败：

- 哈希不一致。
- 程序集加载失败或版本不匹配。
- BinaryFormatter 类型解析失败。
- 出现 allowlist 之外的序列化类型。
- 对象数量、类型数量或标签数量不一致。
- 任何字段为空需要“猜测”才能补齐。
- 任何对旧目录的写操作。

## 8. 产物与后续

建议后续正式产物：

```text
docs/Migration/S0/evidence/manifest.sha256
docs/Migration/S0/evidence/ComUnit_Com_Signal.json
docs/Migration/S0/evidence/ComUnit_Com_Mes.json
docs/Migration/S0/evidence/conversion-report.md
```

本次不创建这些 JSON，因为当前任务只要求设计说明和配置取证；并且现有四份 Markdown 已足以锁定现场快照哈希和协议语义。

## 9. 迁移边界

- 转换器只做 `.dat` → JSON，不负责连接 PLC 或 MES。
- 新系统不长期启用 BinaryFormatter。
- 新 `DevicePlugin` 使用转换后的强类型配置或 JSON DTO。
- 是否保持“复位先于防呆”“写失败即丢弃”“常量 1 心跳”等旧行为，属于协议兼容决策，必须由现场和 PLC 工程确认；不能在迁移工具中顺手修正。
- `ComUnit_UnloadReport`、`ComUnit_CompRemoval` 没有现场配置，不得从源码默认构造参数补出“现场 JSON”。

