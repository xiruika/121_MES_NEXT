# 121MES 新旧项目迁移映射

> 更新日期：2026-12-05
>
> 映射依据：《121MES 业务迁移总清单》
>
> 状态：S0 文档映射；全部业务条目均未实施

> 项目树和设备插件边界以
> [ProjectTreeRefactor.md](ProjectTreeRefactor.md) 为准。

## 1. 使用说明

- 本表保留总清单的原始编号、来源、主归属和迁移阶段。
- “新项目目标”只把原清单的归属名称映射到新项目目录；没有确认的事项不改变主归属。
- 功能摘要来自分析资料，不根据文件名推断。
- “契约触点”不是业务主责，也不表示 Contracts 已有对应接口。
- `04.Production`、`05.Quality` 是已预留领域目录，但总清单没有把现有条目确定归入这两个目录。

## 2. 归属名称映射

| 原清单归属 | 新项目目标 | 处理规则 |
| --- | --- | --- |
| `121MES.App` | `121MES.App` | 宿主、Shell、导航、生命周期和纯界面承载 |
| `DevicePlugin` | `02.Device` | PLC、Socket 设备入口和设备配置模型 |
| `MesPlugin` | `03.Integration` | MES HTTP、DTO、队列、离线存储与补传 |
| `LoginPlugin` | `01.Access` | 本地账号、MES 身份和权限合并 |
| `AlarmPlugin` | `06.Operations` | 设备报警接收、持久化和上报 |
| `StatisticsPlugin` | `06.Operations` | 电芯产量统计 |
| 公共日志服务 | `121MES.App` + `121MES.Contracts` | App 提供实现和 UI 承载，Contracts 提供插件可见抽象 |
| 公共配置服务 | `121MES.App` + `121MES.Contracts`；按原条目拆分 | 宿主提供基础实现和抽象；设备/MES/设置内容按原归属拆分 |
| 未明确 | 仍为待确认 | 不根据新目录名称迁入 `04.Production` 或 `05.Quality` |

> README 把 Socket/FileTransfer 示例归入 `03.Integration`，而总清单把相关 `2-10`、`2-11`、`2-12`、`2-17` 等条目确定为 `DevicePlugin`。本表按用户约束保留总清单归属，差异登记为 `A-04`。

### 2.1 已预留但没有已定条目的目录

| 目录 | 当前映射结论 |
| --- | --- |
| `04.Production` | 只有 `T-00` 决定新增 `ProductionFlow` 后才可能承接生产流程条目；当前 `2-13`、`2-14` 等仍按原归属保留 |
| `05.Quality` | 总清单没有把现有已定条目迁移到 `QualityPlugin`；不得因目录名称自行搬移 |

## 3. `121MES.App`：宿主、Shell 与界面

本组 24 项均已按总清单主归属映射到 `121MES.App`。不属于 App 的业务服务仍由对应插件实现。

| 编号 | 旧来源 | 功能摘要 | 清单原归属 | 新项目目标 | 计划阶段 |
| --- | --- | --- | --- | --- | --- |
| 1-01 | `MESAPP/Program.cs` | 应用入口、单实例和主窗体启动 | 121MES.App | `121MES.App` | S1 |
| 1-02 | `LoadResourceDll.cs` | 旧内嵌 DLL 加载和依赖探测 | 121MES.App（启动引导） | `121MES.App`；改为插件加载边界 | S1 |
| 1-03 | `MainForm.cs`、`MainForm.Designer.cs` | 三层 Tab、状态栏和托盘主界面 | 121MES.App（Shell） | `121MES.App` | S1 |
| 1-04 | `MainForm.cs:263/2358/2370/2514` | 启动隐藏、托盘恢复、关闭只隐藏 | 121MES.App（TrayService） | `121MES.App` | S1 |
| 1-05 | `MainForm.cs:2381` | 系统配置菜单、单例窗口和配置变更回调 | 121MES.App（导航） | `121MES.App` | S1 |
| 1-06 | `MainForm.cs:2415` | 用户登录菜单和权限刷新回调 | 121MES.App | `121MES.App`；权限服务在 `01.Access` | S4 |
| 1-07 | `MainForm.cs:2438` | 应用级注销和界面权限降级 | 121MES.App | `121MES.App`；身份状态由 `01.Access` 提供 | S4 |
| 1-08 | `MainForm.cs:222/2409` | 退出、统计保存、线程和 Socket 关闭 | 121MES.App（ShutdownCoordinator） | `121MES.App`；协调各插件停止 | S8 |
| 1-09 | `MainForm.cs:2444` | 4 级权限驱动 8 个控件 | 121MES.App（订阅权限事件） | `121MES.App`；身份事件主责在 `01.Access` | S4 |
| 1-10 | `MainForm.cs:2500/498-509` | 端口连接状态图标和逐端口气泡 | 121MES.App（UI） | `121MES.App`；状态由 `02.Device` 提供 | S2 |
| 1-11 | `MainForm.cs:2079/2122/2143/2162` | 外设服务器启停、监听设置和手工下发视图 | 121MES.App（视图） | `121MES.App`；Socket 服务在 `02.Device` | S2 |
| 1-12 | `MainForm.cs:2189/322-389` | 通讯单元树和属性面板 | 121MES.App（配置页视图） | `121MES.App`；模型与配置归 `02.Device`/配置服务 | S2 |
| 1-13 | `MainForm.cs:5625-5634` | 局域网机器和共享盘页面 | 121MES.App | `121MES.App`；探测服务在 `02.Device` | S2 |
| 1-14 | `MainForm.cs:4670` 等 26 处 | 26 个工位条码显示和绑定 | 121MES.App（数据绑定） | `121MES.App`；扫码结果由 `02.Device`/`03.Integration` 提供 | S6 |
| 1-15 | `MainForm.cs:5575` | MES 参数回填界面 | 121MES.App | `121MES.App`；数据类型由 `03.Integration`/配置服务提供 | S5 |
| 1-16 | `MainForm.cs:5637` | 保存工厂、产线、机台、工单和工序 | 121MES.App | `121MES.App` | S5 |
| 1-17 | `MainForm.cs:5735`、`ObtainParamForm.cs` | 获取工单/参数、确认、落盘、下发和分发 | 121MES.App（视图） | `121MES.App`；MES 和设备执行由对应插件提供 | S6 |
| 1-18 | `MainForm.cs:6094`、`ManualParamForm.cs` | 手动修改工艺参数 | 121MES.App | `121MES.App` | S6 |
| 1-19 | `MainForm.cs:5467`、`IAddrSetForm.cs` | 12 个 MES 地址、周期、离线开关和废弃 MQ 输入 | 121MES.App | `121MES.App`；6 个 MQ 输入不迁移 | S5 |
| 1-20 | `BatteryNGCodeSetForm.cs` | 电芯 NG `id/NGCode/NGInfo` 维护 | 121MES.App | `121MES.App`；持久化使用公共配置能力 | S5 |
| 1-21 | `MainForm.cs:5487` | MES 在线/离线切换和立即落盘 | 121MES.App | `121MES.App`；运行状态归 `03.Integration` | S5 |
| 1-22 | `MainForm.cs:5496` | 在线/离线/防错三模式切换 | 121MES.App | `121MES.App`；模式策略由 `03.Integration` 执行 | S5 |
| 1-23 | `MainForm.cs:6114/6140/6161/6285/6617/6664/6702` | 7 个 MES 手动测试入口 | 121MES.App（调试页，仅调试构建） | `121MES.App`；具体调用在 `03.Integration`/`06.Operations` | S8 |
| 1-24 | `MainForm.cs:470/475/2521` | 传输日志和 MES 日志表格，最多 300 行 | 121MES.App（日志面板） | `121MES.App`；日志服务实现和 Contracts 抽象 | S1 |

## 4. `02.Device`：设备通信

本组 28 项保留原清单归属。协议语义必须照搬，实现使用 .NET 10 异步和取消模型重写。

| 编号 | 旧来源 | 功能摘要 | 清单原归属 | 新项目目标 | 计划阶段 |
| --- | --- | --- | --- | --- | --- |
| 2-01 | `ComModule/EndPort.cs` | 端口连接、重连、状态和关闭抽象 | DevicePlugin | `02.Device` | S2 |
| 2-02 | `EndPort_Signal.cs` | 信号端口默认 250 ms 串行轮询 | DevicePlugin | `02.Device` | S2 |
| 2-03 | `EndPort_Mes.cs` | MES 流程 PLC 端口轮询 | DevicePlugin | `02.Device`；合并重复轮询实现 | S2 |
| 2-04 | `ComUnit.cs` | 通讯单元基类、读写和地址初始化 | DevicePlugin | `02.Device` | S2 |
| 2-05 | `ComModule_General.cs` | 端口容器和报警回调 | DevicePlugin | `02.Device` | S2 |
| 2-06 | `ComFactory.cs` | 端口/单元工厂；删除损坏的 `CreateComUnit` 路径 | DevicePlugin | `02.Device`；显式注册替代反射工厂 | S2 |
| 2-07 | `EndPort.cs:324/352` | `PLCCom.ini` 与 `ComUnit_*.dat` 读写 | 公共配置服务 + DevicePlugin（模型） | `121MES.App`（配置实现）+ `02.Device`（模型）+ `121MES.Contracts`（配置抽象） | S2 |
| 2-08 | `EndPort_Signal.cs:66`、`EndPort_Mes.cs:70` | 业务线程到通信线程的写队列 | DevicePlugin | `02.Device` | S2 |
| 2-09 | `MainForm.cs:397/410/420/430` | 指令、扫码、下料和上机 4 类设备事件 | DevicePlugin | `02.Device`；跨插件接收需 Contracts 事件边界（A-01） | S3 |
| 2-10 | `MainForm.cs:2122/2143` | `MYSocket.dll` 服务端薄封装 | DevicePlugin（薄封装） | `02.Device` | S2 |
| 2-11 | `MainForm.cs:2207` | Socket 上行报警、回执和指令分发 | DevicePlugin（InboundRouter） | `02.Device` | S3 |
| 2-12 | `MainForm.cs:438/2324/2315` | 指令队列、信号量和自增 `TriggerID` | DevicePlugin（CommandService） | `02.Device` | S3 |
| 2-13 | `MainForm.cs:511-851` | 26 种扫码信号与条码配对、30 秒超时回写 | DevicePlugin（ScanMatchService） | `02.Device`；T-00 若不新增 ProductionFlow则保持此归属 | S6 |
| 2-14 | `MainForm.cs:600-623` | 工单字母结尾/物料数字结尾规则 | DevicePlugin（BarcodeRule） | `02.Device`；T-00 若不新增 ProductionFlow则保持此归属 | S6 |
| 2-15 | `MainForm.cs:498-509` | 多端口连接状态汇总 | DevicePlugin（StatusService） | `02.Device` | S2 |
| 2-16 | `MainForm.cs:2549/5625-5634` | 内网主机和共享盘探测 | DevicePlugin（NetworkProbeService） | `02.Device` | S2 |
| 2-17 | `MainForm.cs:6057` | 工艺参数文件分发到共享盘 | DevicePlugin（FileDistributionService） | `02.Device` | S6 |
| 2-18 | `ComUnit_AcqSignal.cs` | 命令触发、复位、组令和事件 | DevicePlugin | `02.Device` | S3-1 |
| 2-19 | `ComUnit_HeartBeat.cs` | 每 250 ms 写心跳 `"1"` | DevicePlugin | `02.Device` | S3-1 |
| 2-20 | `ComUnit_ScanSignal.cs` | 扫码/下料触发、条码、余量和防呆 | DevicePlugin | `02.Device` | S3-2 |
| 2-21 | `ComUnit_LimitVerify.cs` | 工号校验、权限/用户名写回、注销递归写 | DevicePlugin | `02.Device`；身份来源在 `01.Access` | S3-2 |
| 2-22 | `ComUnit_EquipState.cs` | 读取设备状态并写运行状态/传输日志 | DevicePlugin | `02.Device`；MES 状态上报在 `03.Integration` | S3-1 |
| 2-23 | `ComUnit_ReadMData.cs` | Int/String 数组读取及特殊复位值 `"2"` | DevicePlugin | `02.Device` | S3-4 |
| 2-24 | `ComUnit_CodeReplace.cs` | 电芯码、物料、消耗、完成和 NG 数据握手 | DevicePlugin | `02.Device`；后续替换流程的归属受 T-00/T-01 约束 | S3-3 |
| 2-25 | `ComUnit_CompInstall.cs` | 上机、下机和寿命三分支及配额写回 | DevicePlugin | `02.Device` | S3-3 |
| 2-26 | `ComUnit_UnloadReport.cs` | 设备下料触发、条码、数量、类型和结果 | DevicePlugin | `02.Device`；现场未配置 | S3-4 |
| 2-27 | `ComUnit_CompRemoval.cs` | 零部件下机触发、条码、状态和结果 | DevicePlugin | `02.Device`；现场未配置 | S3-4 |
| 2-28 | `ComUnit_ObtainProcPar.cs` | 8 个工艺参数以英文逗号拼串写一个地址 | DevicePlugin | `02.Device` | S3-4 |

## 5. `03.Integration`、`01.Access`、`06.Operations`：MES 通道

总清单的 MES 段落共 27 项。默认映射为 `03.Integration`，但保留清单中已经确定的例外：

- `3-05` → `01.Access`
- `3-08` → `06.Operations`
- `3-17` → 原清单指定业务 DTO/Contracts 触点，实现仍在 Integration，边界见 A-01
- `3-18` → 配置与运行状态拆分

| 编号 | 旧来源 | 功能摘要 | 清单原归属 | 新项目目标 | 计划阶段 |
| --- | --- | --- | --- | --- | --- |
| 3-01 | `MesMoudle/HttpUtil.cs` | `HttpWebRequest` 同步 POST、硬编码超时 | MesPlugin | `03.Integration` | S5 |
| 3-02 | `MesInterface.cs:38-115` | 统一序列化、POST、反序列化、日志和结果码 | MesPlugin | `03.Integration` | S5 |
| 3-03 | `MesInterface.cs:297-301` | 时间戳加 5 位随机的交易号 | MesPlugin | `03.Integration`；线程安全实现待评审 | S5 |
| 3-04 | `MesInterface.cs:303-343` | 仅日志使用的 JSON 列式压缩 | MesPlugin | `03.Integration`；原文保留与压缩副本拆分 | S5 |
| 3-05 | `MesInterface.UserLoginVerify` | 接口 1：刷卡/密码登录和权限等级 | LoginPlugin | `01.Access`；调用 `03.Integration` 的 HTTP 能力 | S4 |
| 3-06 | `ObtainProcessingInformation` | 接口 2：工单、工序、产品/设备参数和配方 | MesPlugin | `03.Integration` | S5 |
| 3-07 | `MachStatusReport` | 接口 3：设备状态变化和周期上报 | MesPlugin | `03.Integration` | S5 |
| 3-08 | `MachAlarmReport` | 接口 4：设备报警触发/解除 | AlarmPlugin | `06.Operations`；HTTP 传输复用 `03.Integration` | S7 |
| 3-09 | `FeedingReport` | 接口 5：设备上料 | MesPlugin | `03.Integration`；T-00 未确认前不迁移主责 | S6 |
| 3-10 | `UnloadReport` | 接口 6：设备下料和是否耗尽 | MesPlugin | `03.Integration` | S6 |
| 3-11 | `MachProcParamCollect` | 接口 7：三层嵌套过程参数采集 | MesPlugin | `03.Integration` | S6 |
| 3-12 | `ComponentInstallation` | 接口 8：零部件上机、配额和寿命 | MesPlugin | `03.Integration` | S6 |
| 3-13 | `ComponentRemoval` | 接口 9：零部件下机 | MesPlugin | `03.Integration` | S6 |
| 3-14 | `ToolingUsage` | 接口 10：零部件使用次数 | MesPlugin | `03.Integration` | S6 |
| 3-15 | `InboundCheckAndData` | 接口 11：条码入站和响应校验 | MesPlugin | `03.Integration` | S6 |
| 3-16 | `OutboundCheckAndData` | 接口 12：条码出站及四类子集合 | MesPlugin | `03.Integration` | S6 |
| 3-17 | `MesMoudle/MesParamSet.cs` | 49 个请求/响应/本地/UI 模型 | MesPlugin（Contracts） | `03.Integration`（实现）+ `121MES.Contracts`（原清单指定业务 DTO 触点；A-01 未确认） | S5 |
| 3-18 | `MesMoudle/MesParam.cs` | 101 字段 MES 配置、状态、队列和条码缓存 | 公共配置服务 + MesPlugin（状态） | `121MES.App`（配置）+ `121MES.Contracts`（配置抽象）+ `03.Integration`（运行状态） | S5 |
| 3-19 | `MainForm.cs:3797-4580` | 单线程串行处理 6 个 MES 队列 | MesPlugin | `03.Integration`；拆独立处理器 | S5 |
| 3-20 | `MainForm.cs:4412/4540` | 进站/出站离线 XML 落盘 | MesPlugin（OfflineStore） | `03.Integration` | S5 |
| 3-21 | `MainForm.cs:4583-4666` | 离线数据补传 | MesPlugin（OfflineUploader） | `03.Integration` | S5 |
| 3-22 | `MainForm.cs:5513/5487` | MES 客户端、监控线程和在线/离线切换 | MesPlugin | `03.Integration`；切换 UI 在 `121MES.App` | S5 |
| 3-23 | `MainForm.cs:4050` 等 8 处 | 生产模式 3 下 MES 失败不判 NG | MesPlugin | `03.Integration`；最终语义受 A-03 约束 | S5 |
| 3-24 | `MainForm.cs` 14 处重复 | 12 接口公共 8 字段报文头 | MesPlugin | `03.Integration` | S5 |
| 3-25 | `MainForm.cs:5810-6030` | MES 参数编码到本地配方字段的映射 | MesPlugin | `03.Integration`；配置化映射 | S6 |
| 3-26 | `MainForm.cs:1842-2063` | 56 个工艺参数标准值和上下限比对 | MesPlugin | `03.Integration` | S6 |
| 3-27 | `MainForm.cs:2065` | 旧时间字符串格式转换 | MesPlugin（Helper） | `03.Integration` | S6 |

### 5.1 `121MES.Contracts` 的映射边界

当前 Contracts 已存在：

- `IPlugin`
- `IPluginContext`
- `ILogService`
- `IConfigService`

Host 专用的 `IPluginService` 位于 `121MES.App/Services`，不进入插件公共 Contracts。

本阶段没有向 Contracts 添加任何内容。后续可能与 Contracts 相关但尚未决定的边界：

| 来源编号 | 可能的契约内容 | 当前状态 |
| --- | --- | --- |
| 2-09 | 指令、扫码、下料、上机等领域事件 | A-01 未确认 |
| 2-13、2-14 | 扫码匹配结果和条码规则结果 | A-01、T-00 未确认 |
| 3-09～3-16 | 生产流程与 MES 往来业务数据 | A-01、T-00 未确认 |
| 3-17 | MES 请求/响应 DTO | 原清单指定 Contracts 触点，但新 README 边界需要确认 |
| 4-04 | 权限变化事件 | A-01 未确认 |
| 5-01、5-04 | 设备报警接收和日志事件 | A-01 未确认 |
| 6-01、6-03 | 统计输入和统计结果事件 | A-01 未确认 |
| 7-07 | 日志界面事件 | 当前 `ILogService` 不提供集合事件，扩展前需评审 |

## 6. `01.Access`：身份与权限

| 编号 | 旧来源 | 功能摘要 | 清单原归属 | 新项目目标 | 计划阶段 |
| --- | --- | --- | --- | --- | --- |
| 4-01 | `LoginModule/LoginHelper.cs` | 4 个本地账号、DES 密码和隐藏配置文件 | LoginPlugin | `01.Access` | S4 |
| 4-02 | `LoginModule/EUserLevel.cs` | 开发者/管理员/工程师/操作员/未登录枚举 | LoginPlugin | `01.Access` | S4 |
| 4-03 | `ExtraLoginHelper.cs` | MES/刷卡外部权限等级 | LoginPlugin | `01.Access` | S4 |
| 4-04 | `LimitManager.cs` | 本地与外部权限取较低等级并通知界面 | LoginPlugin | `01.Access`；权限事件可能经 Contracts（A-01） | S4 |
| 4-05 | `FormLogin.cs` | 本地用户登录和改密入口 | LoginPlugin | `01.Access` | S4 |
| 4-06 | `FormResetPs.cs` | 原密码验证和新密码确认 | LoginPlugin | `01.Access` | S4 |
| 4-07 | `MainForm.cs:5653` | MES 密码登录、离线降级、操作员和 PLC 回写 | LoginPlugin | `01.Access`；调用 Integration 和 Device | S4 |
| 4-08 | `MainForm.cs:5720` | 员工注销和 PLC 空账号/等级写回 | LoginPlugin | `01.Access` | S4 |
| 4-09 | `MainForm.cs:874-978` | PLC 刷卡校验、MES 登录和离线兜底 | LoginPlugin | `01.Access` | S4 |
| 4-10 | `MainForm.cs:975/5703/5715/5729` | 权限等级、用户名和结果码写 PLC | LoginPlugin（经 DevicePlugin） | `01.Access` + `02.Device` | S4 |

## 7. `06.Operations`：报警

| 编号 | 旧来源 | 功能摘要 | 清单原归属 | 新项目目标 | 计划阶段 |
| --- | --- | --- | --- | --- | --- |
| 5-01 | `MainForm.cs:2213-2233` | 接收 Socket 设备报警并写本地记录 | AlarmPlugin | `06.Operations` | S7 |
| 5-02 | `MainForm.cs:3838-3878` | 批量设备报警上报；修复先清队列导致丢失 | AlarmPlugin | `06.Operations` | S7 |
| 5-03 | `MainForm.cs:3869` | 上升沿 `"1"`/恢复沿 `"2"` 映射 | AlarmPlugin | `06.Operations` | S7 |
| 5-04 | `MainForm.cs:2226-2232` | 报警文本、传输日志和 CSV | AlarmPlugin（写日志服务） | `06.Operations` + `121MES.App` 日志实现/Contracts 抽象 | S7 |
| 5-05 | `MainForm.cs:6733` | 手工补报报警 | AlarmPlugin（调试页） | `06.Operations` | S8 |

## 8. `06.Operations`：统计

| 编号 | 旧来源 | 功能摘要 | 清单原归属 | 新项目目标 | 计划阶段 |
| --- | --- | --- | --- | --- | --- |
| 6-01 | `DataSet/ParamSet.cs:175/260/294` | 13 项统计、NG 明细和 XML 模型 | StatisticsPlugin | `06.Operations` | S7 |
| 6-02 | `MainForm.cs:84-101` | 初始化总计/白班/夜班并加载历史 | StatisticsPlugin | `06.Operations` | S7 |
| 6-03 | `MainForm.cs:3357/3366` | 统计入队和后台计算 | StatisticsPlugin | `06.Operations` | S7 |
| 6-04 | `MainForm.cs:1019-1063` | 班次窗口、跨天和凌晨启动补偿 | StatisticsPlugin | `06.Operations` | S7 |
| 6-05 | `MainForm.cs:1066-1072/236` | 每分钟和退出时保存统计 XML | StatisticsPlugin | `06.Operations` | S7 |
| 6-06 | `MainForm.cs:3446/3466` | 清零当前班次或全部并写审计 | StatisticsPlugin | `06.Operations` | S7 |
| 6-07 | `MainForm.cs:3551-3583` | 13 行统计汇总刷新 | StatisticsPlugin（ViewModel） | `06.Operations` | S7 |
| 6-08 | `MainForm.cs:3645/3665/3722-3793` | NG 明细分页和导航 | StatisticsPlugin | `06.Operations` | S7 |
| 6-09 | `MainForm.cs:3433/3484/3530` | 班次、类型、NG 原因和时间过滤 | StatisticsPlugin | `06.Operations` | S7 |
| 6-10 | `MainForm.cs:3409` | 页签切换启停刷新线程 | StatisticsPlugin | `06.Operations` | S7 |
| 6-11 | `MainForm.cs:3484` | 统计类型与 NG 原因映射 | StatisticsPlugin | `06.Operations` | S7 |

## 9. `121MES.App` + `121MES.Contracts`：公共日志服务

新项目当前没有独立日志插件。宿主已实现 `FileLogService` 和 `ILogService`，但旧日志格式、分类、补偿和 UI 事件尚未迁移。

| 编号 | 旧来源 | 功能摘要 | 清单原归属 | 新项目目标 | 计划阶段 |
| --- | --- | --- | --- | --- | --- |
| 7-01 | `Enity/ALogHelper.cs` | 静态日志总线、队列、后台线程和内存集合 | 公共日志服务 | `121MES.App` 实现 + `121MES.Contracts` 抽象 | S1 |
| 7-02 | `Enity/LogHelper.cs` | GB2312 CSV、尾逗号、占用缓冲和副本文件 | 公共日志服务 | `121MES.App` 实现 | S1 |
| 7-03 | `LogModule/Logger.cs`、`Logger_Data.cs` | 业务数据 CSV 异步写盘 | 公共日志服务 | `121MES.App` 实现 + `121MES.Contracts` 抽象 | S1 |
| 7-04 | `LogModule/Logger.cs:14` | 可选 CT 周期日志和均值 | 公共日志服务 | `121MES.App` 实现；周期样本由 `02.Device` 提供 | S1 |
| 7-05 | `DataSet/ParamSet.cs:638/690/768/824` | 4 类日志模型和列格式 | 公共日志服务 | `121MES.Contracts`（如插件需共享）+ `121MES.App`（落盘） | S1 |
| 7-06 | `PublicVar.cs:48/121/140` 等 | 日志目录、文件名和日期目录两套规则 | 公共日志服务 | `121MES.App` 实现 + `121MES.Contracts` 抽象 | S1 |
| 7-07 | `ALogHelper.cs:51-61` | 传输/MES 日志静态事件 | 公共日志服务 | `121MES.Contracts` 事件边界（A-01）+ `121MES.App` UI | S1 |
| 7-08 | `DataSet/ParamSet.cs:834` | INFO/ALARM/ERROR 及 SAVE/INFO/SHOW 常量 | 公共日志服务 | `121MES.Contracts`（跨插件语义）+ `121MES.App`（保存/UI） | S1 |

## 10. 公共配置服务与系统设置

新项目当前由 `ConfigService`/`IConfigService` 提供字符串配置基础能力。旧 INI/XML/二进制兼容、状态拆分和设置界面尚未迁移。

| 编号 | 旧来源 | 功能摘要 | 清单原归属 | 新项目目标 | 计划阶段 |
| --- | --- | --- | --- | --- | --- |
| 8-01 | `Enity/INIHelper.cs` | Win32 INI 读写封装 | 公共配置服务 | `121MES.App` 配置实现 | S1 |
| 8-02 | `Enity/ExtensionHelper.cs` | INI/XML/JSON/二进制/深拷贝扩展 | 公共配置服务 | `121MES.App` 配置实现；不安全二进制路径不复用 | S1 |
| 8-03 | `DataSet/PublicVar.cs` | 26 字段全局配置和运行状态 | 公共配置服务 | `121MES.App` 配置 + `121MES.Contracts` 抽象；状态由各插件拥有 | S1 |
| 8-04 | `ExtensionHelper.cs:93` + `SysParam.ini` | 11 个 `[RWFlag]` 键和启动回写 | 公共配置服务 | `121MES.App` + `121MES.Contracts` | S1 |
| 8-05 | `MesMoudle/MesParam.cs` | 101 字段真配置、运行状态和队列混写 | 公共配置服务 | `121MES.App` 配置 + `121MES.Contracts` 抽象 + `03.Integration` 状态 | S5 |
| 8-06 | `DataSet/ParamSet.cs:101` | Socket 监听 IP/端口 | 公共配置服务 | `121MES.App` 配置 + `02.Device` Socket | S2 |
| 8-07 | `ComModule/EndPort.cs:330/358` | PLC 连接参数 | 公共配置服务 | `121MES.App` 配置 + `02.Device` | S2 |
| 8-08 | `EndPort.cs:333/359`、`ExtensionHelper.cs:307/345` | `BinaryFormatter` 通讯单元配置及一次性转换 | 公共配置服务（含转换工具） | `121MES.App`/`07.System` 工具 + `02.Device` 模型 | S0/S2 |
| 8-09 | `ParamSet_Mes.cs` + `ObtainProcessParData.ini` | 43 项配方公差的 Std/Max/Min 和废弃 Tol | 公共配置服务 | `121MES.App` 配置 + `03.Integration`/`02.Device` 使用 | S6 |
| 8-10 | `ComModule/ComSettingForm.cs` | 通讯、调试、系统、MES、MySQL 五页设置窗体 | 公共配置服务（界面框架）+ DevicePlugin/MesPlugin（各页内容） | `07.System`（设置编排）+ `02.Device` + `03.Integration` + `121MES.App`（宿主承载） | S2 |
| 8-11 | `ComSettingForm.cs:446-500` | PLC 参数热切换和重连 | 公共配置服务 + DevicePlugin | `07.System` + `02.Device` + `121MES.App`（持久化） | S2 |
| 8-12 | `ConfigForm.cs:531`、`ComSettingForm.cs:420` | 通讯单元 `ScanType` 唯一性和缺项校验 | 公共配置服务 | `121MES.App` 配置校验 + `02.Device` 领域校验 | S2 |
| 8-13 | `ComSettingForm.cs:619-629` | `HKCU\...\Run` 开机自启 | 公共配置服务 | `07.System` 设置 + `121MES.App` 启动策略 | S1 |
| 8-14 | 旧版无；`SaveXml` 直接截断 | 配置原子写入和回读验证 | 公共配置服务 | `121MES.App` 配置实现 + `121MES.Contracts` 抽象 | S1 |
| 8-15 | 旧版无 | 旧 `.dat`、XML、账号和历史数据一次性迁移工具 | 公共配置服务（工具） | `07.System` + `121MES.App` 配置 + `02.Device`/`03.Integration` 导入边界 | S0 |

## 11. 架构待确认项

| 编号 | 当前事实 | 可能目标 | 本阶段结论 |
| --- | --- | --- | --- |
| T-00 | 是否新增 `ProductionFlow` 未决定 | `04.Production` | 不新增、不搬移任何条目 |

若 T-00 决定新增，必须重新确认 `2-13`、`2-14`、`3-09`～`3-16`、`3-19`、`3-23` 和 `T-01` 的边界；本阶段不预写该结果。

## 12. 功能级待确认项 T-01～T-11

| 编号 | 功能摘要 | 清单候选/状态 | 新项目目标结论 | 计划阶段 |
| --- | --- | --- | --- | --- |
| T-01 | 电芯条码替换、CSV 改写、出站报文和统计入队 | MesPlugin / DevicePlugin / 新增数据归档插件 | 未分配；不影响当前已定主责 | S6（确认后） |
| T-02 | 模切/电芯/NG/踢废数据模型和落盘 | 新增数据归档插件 / MesPlugin / 公共日志 | 未分配 | S6（确认后） |
| T-03 | NG 图片共享盘遍历、上传和删除 | AlarmPlugin / MesPlugin / DevicePlugin | 未分配 | S7（确认后） |
| T-04 | MySQL 用户管理 | LoginPlugin / 不迁移 | 未分配 | 不排期 |
| T-05 | MySQL 错误码维护 | 公共配置本地码表 / 不迁移 | 未分配 | 不排期 |
| T-06 | 生产数据查询和 CSV 导出 | 新增数据中心 / 不迁移 | 未分配 | 不排期 |
| T-07 | 设备参数修改记录查询和导出 | 不迁移 / 新建审计 | 未分配 | 不排期 |
| T-08 | MySQL 月末备份 | 公共配置运维任务 / 不迁移 | 未分配 | 不排期 |
| T-09 | 独立 `ConfigTool.exe` | 并入 `07.System` / 保留独立工具 / 不迁移 | 未分配 | 待定 |
| T-10 | PLC 联机调试面板 | `02.Device` 调试页 / 不迁移 | 未分配 | 待定 |
| T-11 | MySQL 连接及明文口令配置 | 公共配置加密 / 随数据库功能废弃 | 未分配 | 待定 |

## 13. 明确不迁移项 N-01～N-10

| 编号 | 对象 | 映射结果 |
| --- | --- | --- |
| N-01 | `RabbitMQService`、`RabbitMQ.Client`、6 个 MQ 配置和界面 | 不迁移 |
| N-02 | `UploadLimitVerify` 空实现 | 不迁移；实际鉴权见 `3-05` |
| N-03 | `button1_Click` 本地 CSV 调试 | 不迁移 |
| N-04 | `button2_Click` 手搓工艺参数 JSON | 不迁移 |
| N-05 | `chart1` 写死示例数据 | 不迁移 |
| N-06 | 启动即移除的 10 个页签 | 当前无入口，不迁移；恢复须另行确认 |
| N-07 | 无写入者的 `StatisticsInfo` 6 列模型 | 不迁移 |
| N-08 | `ComUnit` 4 个无调用虚方法 | 不迁移 |
| N-09 | 损坏且无调用的 `ComFactory.CreateComUnit` | 不迁移，配合 `2-06` 删除 |
| N-10 | `HttpUtil` 3 个无调用方法 | 不迁移，配合 `3-01` 删除 |

## 14. 完整性检查

| 检查项 | 结果 |
| --- | --- |
| `1-01`～`1-24` | 24/24 已映射 |
| `2-01`～`2-28` | 28/28 已映射 |
| `3-01`～`3-27` | 27/27 已映射 |
| `4-01`～`4-10` | 10/10 已映射 |
| `5-01`～`5-05` | 5/5 已映射 |
| `6-01`～`6-11` | 11/11 已映射 |
| `7-01`～`7-08` | 8/8 已映射 |
| `8-01`～`8-15` | 15/15 已映射 |
| `T-00`～`T-11` | 12/12 已登记 |
| `N-01`～`N-10` | 10/10 已登记 |
| 正式业务插件新增 | 0 |
| Contracts 接口修改 | 0 |

所有 128 个已定条目都只是“已映射、未实施”。待确认项关闭前，不把候选目录当作最终归属。
