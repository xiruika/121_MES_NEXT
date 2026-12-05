# 历史数据格式兼容取证（S0-04）

> 取证日期：2026-12-05  
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`  
> 现行历史数据：`D:\MES数据`  
> 较早历史样本：`D:\MES服务器`  
> 取证方式：只读。未修改或删除任何历史文件。  
> 未开发业务数据服务。

## 1. 结论

旧 MESAPP 产生并保留下来的 CSV 不是标准 RFC 4180 CSV，而是固定由旧 `LogHelper` 生成的一种兼容格式：

- 编码为 GB2312。
- 使用 CRLF。
- 每条记录末尾有一个多余 ASCII 逗号。
- 文件末尾没有换行。
- 字段没有 CSV 引号转义。
- 新记录前写换行，数据后不补换行。

该结论同时由源码和真实样本证明：

- `Enity/LogHelper.cs:21-35` 明确使用 `Encoding.GetEncoding("gb2312")`、逐字段追加 `","`、以 `sw.WriteLine("")` 在记录前写换行、以 `sw.Write(data)` 写正文。
- `D:\MES服务器` 的 13 个 CSV 和 `D:\MES数据` 的 11 个 CSV，共 24 个真实文件，全部：
  - 不是有效严格 UTF-8；
  - 可按 GB18030/GB2312 兼容编码解析；
  - 使用 CRLF；
  - 每行末尾为 ASCII 逗号；
  - 文件末尾不是 LF 或 CRLF。

最终“电芯数据”CSV、逐电芯 NG CSV、扫码日志和离线 MES XML 没有找到真实样本。它们只能根据旧源码建立兼容规范，状态为“待实测”，不能把源码推导的示例冒充真实样本。

## 2. 样本与证据范围

### 2.1 实际检查的数据根

| 数据根 | 文件数 | 用途 |
|---|---:|---|
| `D:\MES服务器` | 13 个 CSV | 较早命名方式；包含系统、MES、传输、CT、模切、踢废及临时电芯数据 |
| `D:\MES数据` | 11 个 CSV | 当前带 MachineNo 的命名方式；包含系统、MES、CT |
| 旧项目 `MESAPP\bin\Debug\Solution\电芯产量统计` | 3 个 XML | 白班、夜班、总计统计 XML 真实样本 |

### 2.2 未使用的文件

在外部微信接收目录发现 3 个带 OneDLP 文件头的 CSV。由于：

- 它们是否对应本旧项目版本无法证明；
- 本任务禁止修改历史数据；
- 统一解密工具采用原地覆盖；

本次没有读取或解密这些文件，也没有把它们作为格式证据。

### 2.3 样本置信度

| 数据类别 | 真实样本 | 源码证据 | 结论状态 |
|---|---|---|---|
| 系统日志 CSV | 有，且包含新老命名 | `ALogHelper.cs`、`ParamSet.cs`、`LogHelper.cs` | 已实测 |
| MES 接口日志 CSV | 有，共 6 个文件 | `MesInterface.cs`、`ParamSet.cs` | 已实测 |
| 传输日志 CSV | 有 | `TransferLogDataKit` | 已实测 |
| 扫码日志 CSV | 无 | `TransferScanLogDataKit`、`MainForm.cs` | 待实测 |
| CT 周期记录 CSV | 有，共新老样本 | `CycleLogDataKit`、`EndPort_Signal.cs`、`EndPort_Mes.cs` | 已实测 |
| 电芯临时数据 CSV | 有，71 列版本 | `LaminationDataKit` | 已部分实测 |
| 正式电芯数据 CSV | 无 | `MainForm.cs:1185-1771` | 待实测 |
| NG 电芯数据 CSV | 无 | `MainForm.cs:1776-1814`、`StatisticsResult` | 待实测 |
| 模切数据 CSV | 有 | `DiecuttingDataKit` | 已实测 |
| 踢废数据 CSV | 有 | `ExcludeInfoDataKit` | 已实测 |
| 离线 MES XML | 无 | `SaveXml`、`Inbound/OutboundCheckDataKit` | 待实测 |
| 历史统计 XML | 有 3 个 | `StatisticsDataKit_Battery`、`SaveXml` | 已实测 |

## 3. CSV 公共格式

### 3.1 编码

旧 `LogHelper.WriteToCSV` 固定调用：

```csharp
new StreamWriter(fs, System.Text.Encoding.GetEncoding("gb2312"))
```

证据：

- `Enity/LogHelper.cs:21-35`
- `Enity/LogHelper.cs:38-55`

真实样本：

- 所有 24 个旧 MESAPP CSV 均无法通过严格 UTF-8 解码。
- 按 `gb2312`/`gbk` 兼容解码后，中文表头和内容正常。
- 未发现 UTF-8 BOM。

迁移读取器必须以 GB18030/GB2312 兼容编码读取，不能使用默认 UTF-8。输出新文件时是否继续使用 GB2312 必须由迁移方案明确决定；历史读取不能擅自转码覆盖原文件。

### 3.2 行尾和文件末尾

旧 logger 的真实写入顺序是：

```text
第一条调用：写表头，末尾有逗号，无换行
第二条调用：先写 CRLF，再写数据，末尾有逗号，无换行
后续记录：先写 CRLF，再写数据，末尾有逗号，无换行
```

因此：

- 行间为 CRLF。
- 文件末尾没有换行。
- 每行末尾有逗号。
- 朴素 `Split(',')` 会比逻辑列数多 1 个空字符串。

真实样本核验：

| 数据集合 | CSV 数 | 无文件尾换行 | 全部 CRLF | 全部带尾逗号 | 非 UTF-8 |
|---|---:|---:|---:|---:|---:|
| `D:\MES服务器` | 13 | 13 | 13 | 13 | 13 |
| `D:\MES数据` | 11 | 11 | 11 | 11 | 11 |

### 3.3 无 CSV 引号转义

`LogHelper` 只是：

```csharp
string data = "";
for (...) data += Datas[i] + ",";
sw.Write(data);
```

没有：

- 双引号包裹；
- 双引号转义；
- 逗号转义；
- 多行字段转义。

因此历史 CSV 中存在列数漂移的真实风险，不能假设每一行都严格等于表头列数。

### 3.4 新记录前的换行

`Logger_Data.cs:68-80` 对大多数日志类传 `newLine=true`。`LogHelper` 在数据前 `WriteLine("")`，这解释了为什么样本没有文件尾换行。

### 3.5 例外

| 文件类型 | 写入方式 | 约束 |
|---|---|---|
| 系统/MES/传输/扫码/CT/模切/踢废/NG 统计 | `LogHelper.WriteToCSV` | GB2312、CRLF、尾逗号、无文件尾换行 |
| 正式电芯数据/逐电芯 NG 数据 | `File.WriteAllLines(..., Encoding.GetEncoding("gb2312"))` | GB2312、无尾逗号；文件尾换行方式待真实样本确认 |
| 历史统计 XML | `XmlSerializer` + `FileMode.Create` | UTF-8 XML；真实样本无 BOM、CRLF、无文件尾换行 |
| 离线 MES XML | 同一 `SaveXml` | 结构可推导；编码和换行待实测 |

## 4. 十类历史数据契约

### 4.1 系统日志 CSV

来源：

- `AlarmInfoDataKit.GetHeadTitle()`
- `AlarmInfoDataKit.GetValue()`
- `ALogHelper.Execute()`
- `LogHelper.WriteToCSV`

逻辑列：

```text
时间,类型,描述,来源
```

字段：

| 序号 | 列名 | 旧来源 | 说明 |
|---:|---|---|---|
| 1 | `时间` | `time.ToString("HH:mm:ss:fff")` | 毫秒使用冒号分隔 |
| 2 | `类型` | `信息/报警/错误` | 由 level 映射 |
| 3 | `描述` | `describe` | 历史上可能含未转义逗号 |
| 4 | `来源` | `source` | 历史错误行可能因描述内逗号被推到更后位置 |

历史列数变化实测：

| 样本 | 数据行数 | 朴素 `Split(',')` 长度 |
|---|---:|---|
| `D:\MES服务器\日志记录\2026-11-25\系统日志 2026-11-25.csv` | 10,014 | 8,922 行为 5；1,092 行为 8 |
| `D:\MES服务器\日志记录\2026-11-26\系统日志 2026-11-26.csv` | 2,110 | 2,050 行为 5；60 行为 8 |
| `D:\MES数据\日志记录\2026-12-01\CY102_01#_系统日志_20261201.csv` | 618 | 618 行均为 5 |

其中 5 表示 4 个逻辑列加末尾空字段；8 表示旧描述中有 3 个额外 ASCII 逗号。

当前源码在 `ALogHelper.cs:75-80` 把描述中的 ASCII 逗号替换为中文逗号 `，`，因此新样本恢复 4 个逻辑列。读取历史文件时仍必须兼容旧版 8 段行。

建议兼容解析：

1. 确认至少有“时间、类型、来源”三个边界。
2. 将第 1 段作为时间，第 2 段作为类型。
3. 将最后一个非空段作为来源。
4. 将第 3 段到来源前一段用 ASCII 逗号重新连接为描述。
5. 保留原始行，不自动覆盖。

不得把 `描述` 的直接 `Split(',')` 结果当作固定第 3 列。

### 4.2 MES 接口日志 CSV

来源：

- `MesInterface.HttpPost<T>`
- `MesInterfaceLogDataKit.GetHeadTitle()/GetValue()`
- `Logger.Data`

逻辑列：

```text
时间,调用接口,接口地址,上传数据,反馈数据,调用结果,耗时(ms)
```

| 列 | 类型/格式 | 说明 |
|---|---|---|
| `时间` | `HH:mm:ss` | 日志对象创建时间 |
| `调用接口` | string | 中文接口名 |
| `接口地址` | string | 当时配置的完整 URL |
| `上传数据` | JSON string | 内部 ASCII 逗号被替换为中文逗号 |
| `反馈数据` | JSON string 或错误说明 | 异常时可为 `resultMsg` |
| `调用结果` | `True/False` | `resultCode == "0"` |
| `耗时(ms)` | string | Stopwatch 毫秒，`f0` |

真实样本：

- `D:\MES服务器` 有 2 个文件。
- `D:\MES数据` 有 4 个文件。
- 6 个文件的所有数据行按 ASCII 逗号拆分均为 8 段，即 7 个逻辑列加末尾空字段。
- 请求和响应 JSON 已由旧代码把 ASCII 逗号替换成中文逗号，因此通常不会破坏 7 列边界。

兼容要求：

- 保留原日志中的中文逗号。
- 只有需要重新解析 JSON 时才在副本中把中文逗号恢复为 ASCII 逗号。
- 不能把响应中的中文标点无条件永久替换。
- 旧 `HttpPost` 记录的是未脱敏请求；真实历史日志可能包含登录账号和密码明文。此类字段只能保持在受控历史数据源中，不得在报告、索引、迁移样本或新日志中复制。
- 不得输出或迁移登录请求中的账号、密码等敏感值。

### 4.3 传输日志 CSV

来源：`TransferLogDataKit`

逻辑列：

```text
时间,数据来源,数据内容
```

真实样本：

```text
D:\MES服务器\日志记录\2026-11-25\传输日志 2026-11-25.csv
```

样本仅 1 条数据行，符合 3 个逻辑列加尾逗号的旧 CSV 规则。

风险：

- `dataSource` 和 `dataInfo` 都没有转义。
- `dataInfo` 可能包含条码、报警文本、PLC 地址或逗号。
- 历史读取应按“时间 + 数据来源 + 其余内容”解析，不能假定第三列后没有额外逗号。

### 4.4 扫码日志 CSV

来源：`TransferScanLogDataKit`

源码路径：

- `DataSet/ParamSet.cs:729-765`
- 自动扫码路径 `MainForm.cs:4882-4885`
- 手动路径中的扫码日志写入被注释：`MainForm.cs:5186`

逻辑列：

```text
时间,扫码类型,物料条码
```

格式：

| 列 | 格式 |
|---|---|
| `时间` | `HH:mm:ss:fff` |
| `扫码类型` | `EScanType` 枚举名称 |
| `物料条码` | 扫码值 |

真实样本：未找到。状态为**待实测**。

预期编码和 CSV 行为由 `LogHelper` 推导为 GB2312、CRLF、尾逗号、无文件尾换行。不得将预期格式标成已捕获。

### 4.5 CT 周期记录 CSV

来源：

- `CycleLogDataKit`
- `EndPort_Signal.cs:167-187`
- `EndPort_Mes.cs:167-187`

逻辑列：

```text
时间,交互周期,连接状态
```

| 列 | 格式 |
|---|---|
| `时间` | `HH:mm:ss:fff` |
| `交互周期` | 10 次轮询平均耗时，字符串化 double |
| `连接状态` | `OK/NG` |

真实样本：

- `D:\MES服务器\周期记录\2026-11-25\CT交互 20261125.csv`
- `D:\MES服务器\周期记录\2026-11-26\CT交互 20261126.csv`
- `D:\MES数据\周期记录\2026-12-01..03\CY102_01#_CT交互_yyyyMMdd.csv`

全部样本符合 3 个逻辑列加尾逗号、GB2312、CRLF、无文件尾换行。

### 4.6 电芯临时数据与正式电芯数据 CSV

#### 临时数据

来源：`LaminationDataKit`

临时路径：

```text
<root>\TempDataDir\<BatteryCode>.csv
```

真实样本为 71 列版本：

- `D:\MES服务器\TempDataDir\11-17-03-34-EDP0000.csv`
- `D:\MES服务器\TempDataDir\11-17-03-35-DDP0000.csv`
- `D:\MES服务器\TempDataDir\11-18-02-41-CDP0000.csv`

三个文件均为 GB2312、CRLF、71 个逻辑列、每行尾逗号、无文件尾换行。

#### 正式数据

来源：`MainForm.ReplaceColumnValue`

目标路径：

```text
<root>\设备数据\<DateStr>\电芯数据\
<PublicVar.MachineNo>_<Station>_<yyyyMMdd_HH-mm-ss>_<BatteryCode>.csv
```

处理：

- 用 GB2312 `ReadAllLines` 读取临时文件。
- 按列名定位核心字段。
- 替换裸电芯条码。
- 校验层序列、极性。
- 可选移除 `负极层数`、`正极层数`。
- 将 `单层对齐度结果`、`电芯对齐度结果` 移到末尾。
- 用 GB2312 `WriteAllLines` 写正式文件。

真实正式电芯文件：未找到。状态为**待实测**。

### 4.7 NG 电芯数据 CSV

旧项目实际存在两种“NG 电芯数据”：

#### A. 逐电芯 NG 明细

路径：

```text
<root>\设备数据\yyyy-MM-dd\NG电芯数据\
<PublicVar.MachineNo>_<Station>_<MMdd_HH-mm-ss>_<BatteryCode>.csv
```

内容：调整后的表头 + 仅 `单层对齐度结果 == NG` 的层数据。列结构应与正式电芯数据相同，即最终 71 个逻辑列。

#### B. NG 统计记录

路径：

```text
<root>\设备数据\yyyy-MM-dd\NG电芯数据\
<PublicVar.MachineNo>_NG电芯统计记录_yyyyMMdd.csv
```

来源：`StatisticsResult`

逻辑列：

```text
日期,时间,类型,电芯二维码,备注
```

字段格式：

| 列 | 格式 |
|---|---|
| `日期` | `MM-dd` |
| `时间` | `HH:mm:ss:fff` |
| `类型` | NGReason |
| `电芯二维码` | BatteryCode |
| `备注` | 自由文本，含层数汇总 |

两类 NG CSV 均未找到真实样本。状态为**待实测**。

### 4.8 模切数据 CSV

来源：`DiecuttingDataKit`

真实样本：

- `D:\MES服务器\设备数据\2026-11-25\模切数据\CY102_02#_A_20261125_.csv`
- `D:\MES服务器\设备数据\2026-11-25\模切数据\CY102_02#_B_20261125_.csv`

格式：

- GB2312。
- CRLF。
- 32 个逻辑列。
- 每行尾逗号。
- 无文件尾换行。

完整列序见 [LegacyDataSamples.md](LegacyDataSamples.md) 第 4.4 节。

文件名尾部 `CoilCode` 为空时会出现连续下划线，样本实际以 `_` 结束，不能在迁移时擅自清理。

### 4.9 踢废数据 CSV

来源：`ExcludeInfoDataKit`

真实样本：

```text
D:\MES服务器\设备数据\2026-11-25\CY102_02#_20261125_踢废数据.csv
```

格式：

- GB2312。
- CRLF。
- 10 个逻辑列。
- 每行尾逗号。
- 无文件尾换行。

完整列序见 [LegacyDataSamples.md](LegacyDataSamples.md) 第 4.5 节。

### 4.10 离线 MES XML

来源：

- `MesParam.GetOfflineDataPath()`
- `MesParam.GetInboundOfflinePath()`
- `MesParam.GetOutboundOfflinePath()`
- `ExtensionHelper.SaveXml`
- `InboundCheckDataKit`
- `OutboundCheckDataKit`

路径：

```text
<root>\离线数据\yyyy-MM-dd\条码进站\<serialno>.xml
<root>\离线数据\yyyy-MM-dd\条码出站\<serialno>.xml
```

真实样本：未找到。状态为**待实测**。

XML 结构由 C# 类型和 `XmlSerializer` 可确定，但不能把下述 SourceDerived 结构标成真实捕获。

迁移读取器必须按元素名和嵌套类型读取，不得依赖 XML 元素顺序；旧保存实现使用 `XmlSerializer`，不同 .NET 运行时对命名空间等细节仍待真实样本确认。

## 5. 73 列与 71 列历史版本

### 5.1 变更依据

`更新日志.txt:7-8`：

> 2026年03月16日：电芯临时数据新增两列数据（正极层数与负极层数），电芯二维码替换时在正式电芯数据中再删除这两列。

因此：

- 旧版临时数据：71 个逻辑列。
- 新版临时数据：73 个逻辑列，新增 `负极层数`、`正极层数`。
- 正式电芯数据和逐电芯 NG 明细应继续统一为 71 个逻辑列。

### 5.2 源码阈值

`ParamSet_Mes.LaminationDataKit.SetValue` 使用：

```csharp
if (value.Length >= 72) { /* value[51..71] */ }
if (value.Length >= 74)
{
    CatTier = value[72];
    AnoTier = value[73];
}
```

证据：`DataSet/ParamSet_Mes.cs:392-420`。

这些阈值是“逻辑列数 + 末尾空字段”的结果：

| 逻辑列数 | `Split(',')` 长度 | 解析行为 |
|---:|---:|---|
| 71 | 72 | 可读第 51..71 索引的质量参数；不会读层数列 |
| 73 | 74 | 额外读取索引 72、73 的正极/负极层数 |

如果原始文件没有尾逗号：

- 71 列会因 `71 < 72` 跳过第 51..71 索引的质量参数块。
- 73 列会进入 `>=72` 块，但因 `73 < 74` 漏读正极/负极层数列。

因此兼容读取器必须独立处理“逻辑列数”和“尾空字段”，同时接受：

- 71/73 个逻辑列且无尾逗号；
- 71/73 个逻辑列且带尾逗号。

### 5.3 真实样本状态

- 71 列真实样本：已取得 3 个，均为旧版临时数据。
- 73 列真实样本：未取得明文、可归属样本，状态为**待实测**。

### 5.4 正式数据仍为 71 列

`MainForm.cs:1230-1248` 先按名称识别并删除：

- `单层对齐度结果`
- `电芯对齐度结果`
- `负极层数`（存在时）
- `正极层数`（存在时）

然后把两个对齐度结果列追加到末尾。

因此：

- 输入 71 列：删除 2 个对齐度列，再追加 2 列，仍为 71 列。
- 输入 73 列：额外删除 2 个层数列，再移动 2 个对齐度列，仍为 71 列。

最终正式数据列序见 [LegacyDataSamples.md](LegacyDataSamples.md) 第 4.2 节。

## 6. 按列名映射

历史数据迁移必须按列名映射，不能依赖固定列号。

源码依据：

- `MainForm.cs:1189-1238` 定义核心列名并调用 `headers.IndexOf(...)`。
- `MainForm.cs:1442-1443` 按名称定位极耳带料高度列。
- `MainForm.cs:1455-1458`、`1535-1538` 按名称建索引。
- `MainForm.cs:1610-1615` 按名称定位物料消耗列。
- `更新日志.txt:8` 证明历史列数确实发生过变化。

### 6.1 必须按名称识别的核心列

- `裸电芯条码`
- `叠片工位`
- `叠片层数`
- `极片极性`

缺任一列时应失败并保留原文件，而不是按“第 N 列”继续猜测。

### 6.2 可选历史列

- `单层对齐度结果`
- `电芯对齐度结果`
- `负极层数`
- `正极层数`

### 6.3 处理约束

1. 先解析表头并建立“原列名 -> 原位置”字典。
2. 业务字段通过名称取值。
3. 保留未识别列及原始顺序。
4. 输出重排只作用于迁移副本。
5. 重名表头必须显式报错或记录冲突策略，不能静默取第一个/最后一个。
6. 不得根据 71/73 列数直接套用某一历史版本列号。
7. 旧 `ParamSet_Mes.SetValue` 的位置索引仅用于解释旧运行逻辑，不应成为新持久化读取 API。

## 7. 日期目录与文件命名

### 7.1 两种日期目录规则

源码入口是 `PublicVar.Enable_AppendPrefixForDateFolder`。

| 值 | 日志目录 | 设备数据目录 | 周期记录目录 |
|---|---|---|---|
| `false` | `<root>\<AppName>\日志记录\yyyy-MM-dd` | `<root>\<AppName>\设备数据\yyyy-MM-dd` | `<root>\周期记录\yyyy-MM-dd` |
| `true` | `<root>\<AppName>\日志记录\<MachineNo>_<AppName>_日志记录_yyyy-MM-dd` | `<root>\<AppName>\设备数据\<MachineNo>_<AppName>_设备数据_yyyy-MM-dd` | `<root>\周期记录\<MachineNo>_<AppName>_周期记录_yyyy-MM-dd` |

证据：

- `DataSet/PublicVar.cs:124-131`
- `DataSet/ParamSet.cs:659-666`
- `DataSet/ParamSet.cs:703-710`
- `DataSet/ParamSet.cs:742-749`
- `DataSet/ParamSet.cs:803-810`
- `DataSet/ParamSet_Mes.cs:50-61`
- `DataSet/ParamSet_Mes.cs:436-445`
- `MainForm.cs:1314-1326`

真实样本的 `SysParam.ini` 为：

```text
Enable_AppendPrefixForDateFolder=False
```

现有样本目录均采用 `yyyy-MM-dd` 无前缀形式。带前缀形式有源码和更新日志证据，但没有现场目录样本，状态为**待实测**。

### 7.2 文件命名的两代样本

较早样本：

```text
日志记录\2026-11-25\系统日志 2026-11-25.csv
日志记录\2026-11-25\MES接口调用日志 2026-11-25.csv
日志记录\2026-11-25\传输日志 2026-11-25.csv
周期记录\2026-11-25\CT交互 20261125.csv
```

当前源码/样本：

```text
日志记录\2026-12-01\CY102_01#_系统日志_20261201.csv
日志记录\2026-12-01\CY102_01#_MES接口调用日志 20261201.csv
周期记录\2026-12-01\CY102_01#_CT交互_20261201.csv
```

迁移程序：

- 不能硬编码某一种完整文件名。
- 应先递归发现 CSV，再通过目录名和表头识别类型。
- 保留文件名原样。
- 不得为了套用新命名而重命名或覆盖历史文件。

## 8. 两个 MachineNo

| 配置/字段 | 来源 | 用途 |
|---|---|---|
| `PublicVar.MachineNo` | `SysConfig\SysParam\SysParam.ini` | 本地日志/设备数据目录和文件名前缀 |
| `MesParam.MachineNo` | `SysConfig\MesParam\MesParam.xml` | MES 报文 `machineNo`，以及事件用户为空时的 `eventUser` 回退值 |

证据：

- `DataSet/PublicVar.cs:62,101-102,124-131`
- `MesMoudle/MesParam.cs:150-153,270-271`
- `MainForm.cs:887-892`
- `ComModule/ComUnit_ReadMData.cs:113-123`

真实样本进一步证明二者可能不同：

- 实际日志文件名前缀为 `CY102_01#`。
- 对应 MES 请求 JSON 中的 `machineNo` 为 `XNY-C3-2F-037`。

因此：

- `MachineNo` 不能合并成一个迁移字段。
- 前者是本地数据命名空间。
- 后者是 MES 业务设备编号。
- 目录前缀、文件名、报文设备编号必须分别校验。

## 9. 离线 MES XML 实际结构

本节为旧源码推导，真实样本待实测。

### 9.1 入站

根元素：

```text
InboundCheckDataKit
```

结构：

```xml
<InboundCheckDataKit>
  <eventType>E</eventType>
  <factoryNo>...</factoryNo>
  <workShopSection>...</workShopSection>
  <lineName>...</lineName>
  <transId>...</transId>
  <eventTime>yyyy-MM-dd HH:mm:ss</eventTime>
  <eventUser>...</eventUser>
  <machineNo>...</machineNo>
  <cavity>...</cavity>
  <wipOrderNo>...</wipOrderNo>
  <oprSequenceNo>...</oprSequenceNo>
  <isFirstProcess>...</isFirstProcess>
  <inSnType>...</inSnType>
  <container>...</container>
  <serialnoList>
    <InboundSerialnoDataKit>
      <serialno>...</serialno>
    </InboundSerialnoDataKit>
  </serialnoList>
</InboundCheckDataKit>
```

### 9.2 出站

根元素：

```text
OutboundCheckDataKit
```

主要嵌套：

```text
serialnoList
  OutboundSerialnoDataKit
    serialno
    ProductionMode
    inboundDate
    outBoundDate
    gear
    traceabilityLevel
      OutboundLevelDataKit
        childSerialNo
        slot
    ProductConsume
      OutboundProductConsumeDataKit
        labelNumber
        precisionCode
        qty
        isConsumed
    reasonList
      OutboundReasonDataKit
        reasonCode
    productParam
      OutboundProductParDataKit
        parameterCode
        TextValue
        parameterResults
        seq
```

大小写必须保留，尤其是：

- `ProductionMode`
- `ProductConsume`
- `TextValue`

### 9.3 待实测项

- 当前 `SaveXml` 实际输出的 XML 声明和 namespace。
- 编码是否与统计 XML 一样为 UTF-8 无 BOM。
- 空字符串字段和空集合的实际元素表现。
- 文件末尾是否有换行。
- 旧版本是否曾写过不同的根元素或字段。

## 10. 历史统计 XML

来源：

```text
<Application.StartupPath>\Solution\电芯产量统计\
电芯产量统计_<总计|白班|夜班>_Statistics.xml
```

真实样本：

```text
MESAPP\bin\Debug\Solution\电芯产量统计\
电芯产量统计_总计_Statistics.xml
MESAPP\bin\Debug\Solution\电芯产量统计\
电芯产量统计_白班_Statistics.xml
MESAPP\bin\Debug\Solution\电芯产量统计\
电芯产量统计_夜班_Statistics.xml
```

结构：

```text
StatisticsDataKit_Battery
  Name
  Shift
  Total_All
  Total_C
  BatteryAlign_C
  BatteryShort_C
  BatteryWeigh_C
  Total_D
  BatteryAlign_D
  BatteryShort_D
  BatteryWeigh_D
  Total_E
  BatteryAlign_E
  BatteryShort_E
  BatteryWeigh_E
  Details
```

每个统计块字段：

```text
Name
Date
TotalNum
NgNum
OkNum
NgRatio
OkRatio
Result
```

`Details` 项字段：

```text
Date
Reason
Count
BatteryCode
Remark
```

真实三个样本：

- 根元素 `StatisticsDataKit_Battery`。
- UTF-8、无 BOM、CRLF、无文件尾换行。
- `Date` 均为 `2026-09-22`。
- 所有统计块计数为 0。
- `Details` 为空。

这是启动/清零后的零计数快照，不能证明当天没有生产，也不能作为产量基线。

## 11. 迁移验收要求

- [x] 系统日志、MES 日志、传输日志、CT、临时电芯、模切、踢废和统计 XML 已取得真实样本。
- [x] 24 个旧 MESAPP CSV 的 GB2312、CRLF、尾逗号、无文件尾换行已用字节验证。
- [x] 系统日志历史列数漂移已量化。
- [x] 73/71 列变化有源码、更新日志和 71 列真实样本三类证据。
- [x] 列名映射、日期目录、两个 MachineNo 已形成明确迁移规则。
- [x] 离线 XML 和历史统计 XML 结构有源码依据。
- [x] 无样本的扫码日志、正式电芯数据、NG 数据和离线 XML 明确标记为待实测。
- [x] 未修改任何历史数据。
- [x] 未开发业务数据服务。

### 11.1 待实测清单

1. 取得至少一个真实扫码日志 CSV。
2. 取得至少一个正式电芯数据 CSV。
3. 分别取得逐电芯 NG 明细和 NG 统计记录 CSV。
4. 取得至少一个入站离线 XML 和一个出站离线 XML。
5. 取得一个 73 列临时电芯 CSV。
6. 取得一个 `Enable_AppendPrefixForDateFolder=True` 的真实目录样本。
7. 确认真实正式电芯文件的文件尾换行行为。
