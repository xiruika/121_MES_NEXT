# 121MES 旧系统迁移总体说明

> 文档阶段：S0-01 迁移工作区建立
>
> 编制日期：2026-12-05
>
> 旧项目：`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`
>
> 新项目：`E:\代码\CSharpProjects\121MES.Next`
>
> 本阶段性质：只读检查与文档建立，不修改任何业务代码

> 当前项目树已另行完成重构，结构以
> [ProjectTreeRefactor.md](ProjectTreeRefactor.md) 为准。

## 1. 本阶段目标

本阶段用于为旧 WinForms MES 系统迁移到新 WPF 插件化系统建立可追溯的书面基线。范围包括：

- 核对旧、新项目结构和公共能力。
- 完整读取指定的六份旧系统分析资料。
- 保留《121MES 业务迁移总清单》中的原始编号和既定归属。
- 建立新旧项目功能映射、进度、待确认事项和决策记录。
- 明确哪些事项已确认、哪些仍未确认。

本阶段不包含：

- 修改旧项目。
- 修改 `121MES.App`、`121MES.Contracts`、示例插件或测试的现有业务代码。
- 新增正式业务插件。
- 修改 Contracts 接口。
- 设计或实现数据库、通信协议、报文、设备流程或界面。
- 对资料中未明确的事项作业务或架构决策。

## 2. 资料核验

### 2.1 实际资料路径

提示中的目录 `C:\Users\C1671ZYK\Desktop\121MES_项目分析` 不存在。经只读搜索，实际资料位于：

```text
C:\Users\C1671ZYK\Desktop\121_MES_项目分析
```

实际文件名与提示名称存在空格差异，但六份资料齐全：

| 实际文件 | 本次处理 |
| --- | --- |
| `121MES业务迁移总清单.md` | 完整读取 |
| `MainForm功能拆分清单.md` | 完整读取 |
| `旧项目结构分析报告.md` | 完整读取 |
| `设备通信模块分析.md` | 完整读取 |
| `MES接口分析.md` | 完整读取 |
| `旧项目配置和数据分析.md` | 完整读取 |

### 2.2 加密头检查

读取前按 OneDLP 文件头 `%ONEDLP_HEADER%` 进行检查：

- 六份分析资料均为普通文本，不含 OneDLP 头。
- 对三个根目录下 192 个相关 `.cs`、项目/配置、`.md`、`.ini`、`.xml` 和 DLL 文件按完整 16 字节头复检，均不含 OneDLP 头。
- `PLC.dll`、`MYSocket.dll`、`MysqlMoudle.dll`、`ComControl.dll`、`CustomControl.dll` 均为普通 PE 文件。
- 因此本次读取不需要调用 OneDLP 解密工具。

### 2.3 资料权威性与冲突规则

- 业务编号、主要归属和迁移阶段以《121MES 业务迁移总清单》为准。
- 设备协议、MES 接口、配置和数据格式的细节以对应专项分析资料为准。
- 新项目目录职责和插件边界以新项目 `README.md`、解决方案和实际源码为准。
- 若摘要性描述与专项证据冲突，保留差异并登记到 [MigrationIssues.md](MigrationIssues.md)，不自行选择业务结论。
- 旧项目源文件或专项分析中无法确证的内容均标记为待确认，不根据文件名推断行为。

## 3. 旧项目基线

旧解决方案 `MESAPP.sln` 包含 8 个项目，目标框架均为 .NET Framework 4.8：

| 旧项目 | 类型 | 在旧系统中的职责 |
| --- | --- | --- |
| `MESAPP` | WinExe / WinForms | 主程序、主窗体、业务编排和大部分业务界面 |
| `ComModule` | Library | PLC 端口、通讯单元、设备轮询和系统设置窗体 |
| `MesMoudle` | Library | MES HTTP 接口、请求/响应模型和 MES 配置 |
| `DataSet` | Library | 公共变量、枚举、统计模型和日志数据模型 |
| `Enity` | Library | INI/XML/二进制读写、日志、文件、网络等工具 |
| `LoginModule` | Library | 本地账号、权限合并和登录窗体 |
| `LogModule` | Library | 业务数据和周期日志的异步落盘 |
| `ConfigModule` | WinExe | 独立通信配置工具 `ConfigTool.exe` |

旧系统的主要技术约束：

- WinForms 与 `System.Windows.Forms`。
- 多个静态单例和实例级“全局状态”。
- 同步 HTTP、`Thread`/`Thread.Abort` 和大量 `Control.Invoke`。
- `BinaryFormatter` 持久化 `ComUnit_*.dat`。
- 配置、运行状态和队列混写在部分 XML/INI 中。
- `PLC.dll` 与 `MYSocket.dll` 为旧运行时下的无源码依赖。

## 4. 新项目基线

新解决方案 `121MES.Next.sln` 当前包含 5 个项目，目标框架为 `net10.0-windows`：

| 新项目 | 当前职责 |
| --- | --- |
| `121MES.App` | WPF 宿主、插件发现/加载、菜单与内容区域、日志、配置和生命周期协调 |
| `121MES.Contracts` | 宿主与插件之间的公共契约 |
| `121MES.SamplePlugin` | 标准界面插件示例 |
| `121MES.TestPlugins` | 加载、上下文和生命周期测试插件 |
| `121MES.Tests` | xUnit 自动化测试 |

正式业务插件目录已预留：

| 新目录 | README 中定义的领域 |
| --- | --- |
| `121.Plugins/01.Access` | `LoginPlugin` |
| `121.Plugins/02.Device` | `DevicePlugin` |
| `121.Plugins/03.Integration` | `SocketPlugin`、`FileTransferPlugin` |
| `121.Plugins/04.Production` | `ProductionPlugin` |
| `121.Plugins/05.Quality` | `QualityPlugin` |
| `121.Plugins/06.Operations` | `AlarmPlugin`、`StatisticsPlugin` |
| `121.Plugins/07.System` | `SettingsPlugin` |

上述目录当前仅为分类入口，尚无正式业务插件项目。本阶段未新增插件。

### 4.1 新宿主已具备的能力

- 从 `Plugins/<PluginPackageName>/` 扫描直属插件包。
- 从 `plugin.json` 读取入口 DLL。
- 使用独立、不可回收的 `AssemblyLoadContext` 加载插件。
- 强制使用宿主提供的 `121MES.Contracts`，校验 Contracts 版本和公钥标识。
- 校验重复插件 Id、重复入口程序集、重复实例和依赖路径逃逸。
- 插件级初始化、启动、停止、重复启停串行化和异常隔离。
- 插件状态通知、菜单状态显示、界面创建失败降级。
- 通过 `Plugins.AutoStart.<Id>` 覆盖自动启动设置。
- 退出时以 10 秒总预算停止自动启动和全部插件任务。
- `Config/settings.json` 原子写入和每日文件日志。

### 4.2 新宿主当前边界

- `121MES.Contracts` 当前只包含插件、插件上下文、插件服务、日志和配置接口。
- Contracts 当前没有设备、MES、权限、报警、统计或生产流程的领域契约。
- 正式插件目前只允许引用 Contracts，不得引用 App 或其他插件实现。
- 业务实现尚未开始。

## 5. 迁移范围结论

《121MES 业务迁移总清单》已给出以下基线：

| 类别 | 数量 |
| --- | ---: |
| 已定主归属条目 | 128 |
| 功能级待确认 `T-01`～`T-11` | 11 |
| 架构级待确认 `T-00` | 1 |
| 明确不迁移项 `N-01`～`N-10` | 10 |

本阶段已把 128 个已定条目逐一映射到新项目目标，并保留 `T-00`～`T-11` 和 `N-01`～`N-10` 的原编号。

已经明确的总体迁移方向：

- `121MES.App` 承担宿主、导航、生命周期和非业务基础设施。
- `01.Access` 承担身份与权限。
- `02.Device` 承担 PLC、Socket 设备入口和设备配置模型。
- `03.Integration` 承担 MES HTTP 通道、报文、队列和离线补传。
- `06.Operations` 承担报警和统计。
- 公共日志、配置通过宿主实现和 Contracts 能力向插件暴露。
- `07.System` 用于系统设置领域；具体拆分仍按原清单逐项保留。
- `04.Production` 和 `05.Quality` 已预留，但总清单没有把现有条目移入这两类；不得据目录名自行搬移。

未明确的迁移范围：

- 是否新增 `ProductionFlow`。见 `T-00`。
- `T-01`～`T-11` 的业务归属或去留。
- MES DTO 和跨插件业务事件在 `121MES.Contracts` 中的边界。
- `PLC.dll`、`MYSocket.dll` 在 .NET 10 下的真实兼容性。
- MES 统一网关及未消费字段范围。
- 旧环境、现场配置和历史数据可取得性。

## 6. 新项目基线验证

本次以现有已构建产物执行：

```text
dotnet test .\121MES.Next.sln --no-build --nologo
```

结果：

```text
通过: 81
失败: 0
跳过: 0
总计: 81
```

该结果只证明当前宿主、示例插件和测试基础设施基线正常，不代表任何旧业务功能已经迁移。

## 7. 文档索引

- [MigrationMapping.md](MigrationMapping.md)：128 个已定条目、12 个待确认项和 10 个不迁移项的映射。
- [MigrationProgress.md](MigrationProgress.md)：阶段、完成项、证据缺口和下一步。
- [MigrationIssues.md](MigrationIssues.md)：全部待确认问题和资料冲突。
- [MigrationDecisions.md](MigrationDecisions.md)：已明确的迁移约束与尚未作出的决策。

## 8. S0 出口判断

本阶段完成了迁移文档工作区，但 S0 整体尚未完成。至少仍缺：

- 旧运行环境可用性确认。
- PLC、Socket 和运行时兼容性实测。
- `ComUnit_*.dat`、PLC 参数和 MES 参数的现场快照。
- 12 个 MES 接口的真实请求/响应 fixture。
- 至少 3 天现场历史数据样本。
- `T-00`～`T-11` 及相关补充问题的确认结果。

在这些证据和确认完成前，不应开始正式业务插件实现。
