# 121MES 迁移决策记录

> 更新日期：2026-12-05
>
> 本文件只记录已经明确的约束和决策。尚未决定的事项保留在 [MigrationIssues.md](MigrationIssues.md)。

## 1. 本阶段已明确

| 编号 | 决策/约束 | 依据 | 影响 |
| --- | --- | --- | --- |
| DEC-001 | 本任务只建立迁移文档，不进行业务开发。 | 用户 S0-01 要求 | 本阶段无业务代码、Contracts 或插件变更 |
| DEC-002 | 不修改旧项目。 | 用户约束 | 旧项目仅作只读分析 |
| DEC-003 | 不修改新项目现有业务代码。 | 用户约束 | App、Contracts、示例插件和测试保持原状 |
| DEC-004 | 不新增正式业务插件。 | 用户约束 | `121.Plugins` 只保留分类目录 |
| DEC-005 | 不修改 Contracts 接口。 | 用户约束 | 业务契约扩展留待后续评审 |
| DEC-006 | 不删除现有文件。 | 用户约束 | 本阶段只新增五个迁移文档 |
| DEC-007 | 不根据文件名推断业务行为。 | 用户约束和旧资料证据规则 | 行为只依据专项分析中的代码证据或现场确认 |
| DEC-008 | 原始迁移编号必须保留。 | 用户要求 | 映射覆盖 `1-01`～`8-15`、`T-00`～`T-11`、`N-01`～`N-10` |
| DEC-009 | 不修改总清单中已经确定的归属。 | 用户要求 | 目录别名映射不改变主责业务；跨插件边界未确认时不搬移 |
| DEC-010 | 资料未明确的内容标记待确认。 | 用户约束 | 所有未证实结论登记在 Issues |

## 2. 新项目架构基线

| 编号 | 已明确事实 | 依据 | 迁移含义 |
| --- | --- | --- | --- |
| DEC-011 | 新项目采用 .NET 10、WPF、MVVM 和插件化架构。 | README、csproj | 旧 WinForms、`.NET Framework 4.8` 实现不能直接平移 |
| DEC-012 | `121MES.App` 负责宿主、插件发现/加载、菜单、内容承载和生命周期。 | README 和 App 源码 | 业务逻辑不进入 App |
| DEC-013 | `121MES.Contracts` 是宿主与插件公共契约层。 | README 和 Contracts 源码 | 业务实现不放入 Contracts |
| DEC-014 | 正式插件只通过 Contracts 与宿主交互，不引用 App 或其他插件实现。 | README | 插件之间的数据交换需要公共契约评审 |
| DEC-015 | 正式业务插件位于 `121.Plugins/<业务领域>/`。 | README | 目录分类不得与 `SamplePlugin`、`TestPlugins` 混用 |
| DEC-016 | 插件由 `plugin.json` 指定入口 DLL，由独立 `AssemblyLoadContext` 加载。 | 发现/加载器源码 | 部署必须保留插件包目录和私有依赖 |
| DEC-017 | 插件重复 Id、重复入口程序集和重复实例被拒绝。 | App 源码和测试 | 新插件 Id 必须稳定且全局唯一 |
| DEC-018 | 插件启动/停止使用取消令牌，并串行化同一插件的生命周期。 | Contracts、生命周期源码和测试 | 不使用旧式 `Thread.Abort` |
| DEC-019 | 宿主退出插件等待总预算为 10 秒。 | App 和测试 | 插件 `StopAsync` 必须可取消、可结束 |
| DEC-020 | 宿主当前提供 `Config/settings.json` 原子写入和每日文件日志。 | App 源码和测试 | 可作为新项目基础能力，但不代表旧格式和行为已兼容 |

## 3. 领域目录映射

以下映射来自 README，属于目录分类，不等于所有旧功能已经最终归属：

| 领域目录 | 已定义用途 |
| --- | --- |
| `01.Access` | `LoginPlugin` |
| `02.Device` | `DevicePlugin` |
| `03.Integration` | `SocketPlugin`、`FileTransferPlugin` |
| `04.Production` | `ProductionPlugin` |
| `05.Quality` | `QualityPlugin` |
| `06.Operations` | `AlarmPlugin`、`StatisticsPlugin` |
| `07.System` | `SettingsPlugin` |

映射到总清单时采用以下别名：

| 原清单名称 | 新项目目录 |
| --- | --- |
| `121MES.App` | `121MES.App` |
| `DevicePlugin` | `02.Device` |
| `MesPlugin` | `03.Integration` |
| `LoginPlugin` | `01.Access` |
| `AlarmPlugin` | `06.Operations` |
| `StatisticsPlugin` | `06.Operations` |
| 公共日志服务 | 宿主 `121MES.App` 实现 + `121MES.Contracts` 抽象 |
| 公共配置服务 | 宿主 `121MES.App` 配置实现 + `121MES.Contracts` 抽象 + 按清单拆分至 `07.System`/领域插件 |

`04.Production` 和 `05.Quality` 已预留，但没有被本阶段用来改变任何已定条目。

## 4. 迁移主责原则

| 编号 | 原则 | 状态 |
| --- | --- | --- |
| DEC-021 | 一个功能只保留一个业务主责方，跨插件协作通过公共契约定界。 | 已明确原则 |
| DEC-022 | 本阶段按总清单把设备协议和设备入口暂映射到 `02.Device`，把 MES 报文和通道暂映射到 `03.Integration`；README 对 Socket/FileTransfer 的 `03.Integration` 分类尚待 A-04 关闭。 | 总清单与 README 存在分类差异，当前不改变主责 |
| DEC-023 | 身份与权限归 `01.Access`；PLC 权限结果写回属于 `02.Device` 边界。 | 已按总清单采用 |
| DEC-024 | 报警和统计归 `06.Operations`。 | 已按总清单采用 |
| DEC-025 | 配置/状态/队列应分开存储，不沿用旧 `MesParam.xml` 混写方式。 | 总清单明确要求，具体实现待后续 |
| DEC-026 | 配置写入采用临时文件、原子替换和回读校验。 | 新 `ConfigService` 已有部分基础，旧配置迁移仍待实现 |
| DEC-027 | 协议结果码、复位值、缩放系数、单元顺序和线上字段拼写不得擅自修改。 | 设备/MES 专项分析明确 |
| DEC-028 | 旧 `BinaryFormatter` 配置只能通过一次性迁移转换；新系统不长期启用不安全反序列化。 | 总清单和专项分析明确 |

## 5. 明确保留的标识和数据边界

| 编号 | 已明确事实 |
| --- | --- |
| DEC-029 | `PublicVar.MachineNo` 与 `MesParam.MachineNo` 是两个不同语义的值，不能合并。 |
| DEC-030 | 旧 MES 线上拼写 `contaienr`、`BomVesion`、`dateType`、`istextCell`、`tureTemp`、`productno` 不得直接改名。 |
| DEC-031 | 扫码超时、结果码、PLC 握手和单元顺序属于协议契约，不能在迁移中“顺手优化”。 |
| DEC-032 | 旧系统明确不迁移项 `N-01`～`N-10` 保持可追溯，不在本阶段恢复或重新设计。 |

## 6. 当前没有作出的决策

以下事项没有在本阶段决定：

- 是否新增 `ProductionFlow`。
- `T-01`～`T-11` 的归属、保留或废弃。
- MES 业务 DTO 和跨插件事件是否进入 Contracts。
- `ProductionPlugin`、`QualityPlugin` 的正式业务范围。
- `PLC.dll`、`MYSocket.dll` 的最终运行时策略：直接复用、兼容宿主、替换或放弃。
- `MES` 统一网关、未消费字段和接口最终契约。
- MySQL、RabbitMQ、NG 图片、独立配置工具和 PLC 调试面板去留。
- 旧配置和历史数据的具体导入策略。
- 现场默认值、遗留键和冲突数据的处理结果。

## 7. 决策更新规则

后续确认结果应使用稳定编号追加，不覆盖历史记录。建议格式：

```text
DEC-xxx
日期：
决策：
依据：
影响编号：
关闭的待确认项：
```

未关闭的待确认项不得先写成“已决定”。

## 8. S0-05 前置条件核查记录

> 本节记录验收门禁和已证实的约束，不包含 Codex 代替业务方作出的功能或架构选择。

### 8.1 已确认的验收约束

| 编号 | 已确认约束 | 依据 | 影响 |
| --- | --- | --- | --- |
| DEC-033 | 六项正式迁移前置条件未全部关闭前，S0 不得标记为通过，正式业务插件不得以“迁移完成”名义开工。 | 用户 S0-05 完成标准；原迁移总清单第 9 节“不满足不要开工” | S0 保持未验收，S1～S8 只能开展准备、取证或受控技术验证 |
| DEC-034 | `.NET Framework 4.8` 中存在可用运行时并使两个 `.dat` 成功只读反序列化，不等于旧系统端到端运行已验证。 | [BinaryFormatterConversionPlan.md](S0/BinaryFormatterConversionPlan.md)；[PlcConfigurationSnapshot.md](S0/PlcConfigurationSnapshot.md) | 条件 1 保持 `技术验证中`，不得写成完整运行验收 |
| DEC-035 | 12 个 MES fixture 当前均为 `SourceDerived`、`isRealCapture=false`，不能作为真实 MES 报文或响应契约已确认的证据。 | [MesApiCaptureStatus.md](S0/MesApiCaptureStatus.md) | 条件 3、4 及 S5 不得依据 fixture 验收；必须取得 MES 侧书面确认和真实/等效响应证据 |
| DEC-036 | 现有历史样本覆盖若干日期和已取得格式，但缺少 NG、离线入站/出站和补传残留，不能判定“三天历史样本已取得”。 | [LegacyDataSamples.md](S0/LegacyDataSamples.md)；[LegacyDataCompatibility.md](S0/LegacyDataCompatibility.md) | 条件 6 为 `阻塞`；T-01、T-02 和历史兼容验收不得对拍通过 |
| DEC-037 | 在缺少 `.NET 10` 实测证据时，不得直接复用、替换或放弃 `PLC.dll`、`MYSocket.dll`，也不得据此排定 S2～S6 的最终实现方案。 | [MigrationIssues.md](MigrationIssues.md) `D-01`、`D-02` | 条件 2 保持 `技术验证中` |
| DEC-038 | 本次 S0-05 只更新迁移文档，不修改旧项目、新业务代码、Contracts、插件或测试。 | 用户 S0-05 范围 | 业务实现无变化 |

### 8.2 六项门禁状态

| 前置条件 | 状态 | 当前结论 |
| --- | --- | --- |
| 1. 旧项目可在 .NET Framework 4.8 环境运行 | `技术验证中` | 运行环境与两个 `.dat` 反序列化已有证据；完整旧程序运行和真实接口 fixture 尚未验收。 |
| 2. `PLC.dll`、`MYSocket.dll` 已在 .NET 10 实测 | `技术验证中` | 两个 DLL 的 `.NET 10` 实测为 0/2，当前无通过证据。 |
| 3. MES 统一网关地址已确认 | `待用户确认` | 旧配置仅能证明历史地址和多前缀并存；正式网关、环境、12 个路径和鉴权均待外部书面确认。 |
| 4. MES 未消费字段已确认 | `待用户确认` | 候选字段已识别，但没有 MES 侧字段承诺和迁移验收口径。 |
| 5. `T-00` 与 `T-01`～`T-11` 已决策 | `待用户确认` | 12 项均无书面业务或架构结论。 |
| 6. 至少三天历史数据样本，含 NG、离线和补传残留 | `阻塞` | 已有多日记录，但缺少 NG、离线 XML 和补传残留，不足以关闭条件。 |

统计：`已确认` 0 项、`技术验证中` 2 项、`待用户确认` 3 项、`阻塞` 1 项。

### 8.3 仍未作出的业务/架构决策

这些事项不能由 Codex 根据源码、文件名、旧默认值或当前样例推定为最终规则：

- `T-00`：是否新增 `ProductionFlow`。
- `T-01`：电芯条码替换职责。
- `T-02`：业务数据模型与落盘职责。
- `T-03`：NG 图片上传。
- `T-04`：MySQL 用户管理。
- `T-05`：MySQL 错误码维护。
- `T-06`：生产数据查询与 CSV 导出。
- `T-07`：设备参数修改记录查询与导出。
- `T-08`：MySQL 月末自动备份。
- `T-09`：独立配置工具 `ConfigTool.exe`。
- `T-10`：PLC 联机调试面板。
- `T-11`：MySQL 连接配置。
- `A-01`～`A-04`：Contracts 业务 DTO/事件边界、`04.Production`/`05.Quality` 归属、生产模式 3 失败放行语义、Socket/文件职责边界。

其中 `T-00`～`T-11` 必须由业务方确认；`A-01`～`A-04` 必须由业务方与架构负责人共同确认。
