# 121MES.Next 架构简化检查报告

> 检查日期：2026-12-05  
> 检查范围：解决方案、全部 `.csproj`、`121MES.App`、`121MES.Contracts`、
> `121.Plugins`、`121MES.SamplePlugin`、`121MES.TestPlugins`、
> `121MES.Tests`、`tools`、`build` 及仓库中的主要文档。  
> 检查方式：静态结构、项目引用、符号使用、文档对照；并以现有测试产物运行了一次
> `dotnet test .\121MES.Tests\121MES.Tests.csproj --no-build --no-restore`，
> 结果为 137 项通过、0 失败。  
> 修改约束：本次未修改、删除或重构生产代码及测试代码，只新增本报告。

> 历史快照说明：本报告中的目录和项目路径记录的是项目树重构前的状态。
> 当前结构及迁移对照见 [ProjectTreeRefactor.md](../Migration/ProjectTreeRefactor.md)。

> 2026-12-05 整改更新：本次代码简化已处理 P2-01 的 App/工具耦合、
> P2-03 的 Host 专用接口位置和 P2-04 的菜单状态镜像；P2-05 的解析器已移出 App，
> 但其单类体量问题仍保留在 ConfigImporter 中。

## 1. 结论摘要

| 严重度 | 数量 | 结论 |
| --- | ---: | --- |
| P1 | 2 | 测试/示例插件会无条件进入宿主运行包；README 对解决方案和部署边界的描述与代码不一致。 |
| P2 | 11 | 主要问题是旧迁移代码耦合到 WPF Host、一个未使用的通讯单元注册表、Host 专用接口放入 Contracts、状态多层镜像、测试替身重复和工具可发现性不足。 |
| P3 | 6 | 主要是个位数文件目录、预留空目录、少量薄包装和重复 MSBuild 公共属性；这些设计大多有明确边界或模板价值，不建议只为减少文件数而合并。 |

整体上，当前插件边界没有出现严重失控：

- 三个插件项目都没有直接引用另一个插件项目。
- 正式插件只引用 `121MES.Contracts`。
- `121MES.App` 对插件项目使用的是
  `ReferenceOutputAssembly=false` 的构建/部署引用，不存在生产代码中的插件具体类型依赖。
- `AppStartupService`、`PluginLifecycleService`、`PluginRegistry` 分别承载应用根生命周期、
  单插件生命周期和注册状态，职责并不相同，不应合并。
- 没有发现需要整体重构的多层空壳目录或成串转发包装。

最需要优先处理的是运行包隔离，而不是减少类或文件夹数量。

## 2. 仓库现状快照

| 项目 | 数量/状态 |
| --- | --- |
| 解决方案 | 1 个：`121MES.Next.sln` |
| `.csproj` | 8 个 |
| 主解决方案中的项目 | 7 个 |
| 不在主解决方案中的项目 | 1 个：`tools/121MES.MYSocketProbe/121MES.MYSocketProbe.csproj` |
| 插件清单 | 3 个：DevicePlugin、SamplePlugin、TestPlugins |
| C# 源文件 | 82 个（不含 `bin`、`obj`、`artifacts`） |
| 测试快照 | 137 项通过 |

主解决方案当前包含以下项目：

1. `121MES.App`
2. `121MES.Contracts`
3. `121MES.Tests`
4. `121MES.TestPlugins`
5. `121MES.SamplePlugin`
6. `121.Plugins/02.Device/121MES.DevicePlugin`
7. `tools/121MES.ConfigImporter`

## 3. P1：优先处理

### P1-01：测试和示例插件会被无条件装入宿主运行包

**文件**

- `121MES.App/121MES.App.csproj:16`
- `121MES.App/121MES.App.csproj:19`
- `121MES.App/121MES.App.csproj:28`
- `build/PluginDeployment.targets:8`
- `121MES.TestPlugins/LifecycleTestPlugins.cs:170`
- `121MES.TestPlugins/LifecycleTestPlugins.cs:200`
- `121MES.TestPlugins/LifecycleTestPlugins.cs:362`
- `121MES.SamplePlugin/ExamplePlugin.cs:207`

**当前职责**

`121MES.App` 无条件引用 SamplePlugin、TestPlugins 和 DevicePlugin；插件构建目标再把
每个插件包写入 `121MES.App/Plugins/<PluginPackageName>`。App 又把整个
`Plugins/**/*` 复制到运行输出。

**问题原因**

当前没有任何 `Debug`、配置名或显式开关限制。按照现有 MSBuild 定义，Release
构建也会包含 SamplePlugin 和 TestPlugins。TestPlugins 中存在
`RunningPluginA`、`StartFailurePlugin`、`AutoStartRecoveryPlugin` 等
`AutoStart == true` 的测试类型，其中一部分会故意失败。正常宿主启动时会加载这些
程序集，并可能自动启动测试后台任务、产生预期内故障日志，甚至把测试插件显示到
生产菜单。这是实际运行和交付风险，不只是测试代码整洁问题。

**建议处理**

- 将 SamplePlugin、TestPlugins 的项目引用和插件部署限定为 Debug 或显式
  `UseDevelopmentPlugins=true`。
- Release 构建只包含正式插件包，并在构建后检查运行输出中没有
  `SamplePlugin`、`TestPlugins` 目录。
- 自动测试需要测试插件时，将其部署到临时测试目录，不依赖 Host 的正式
  `Plugins` 目录。
- 不改变现有插件发现协议，也不改变插件架构。

### P1-02：README 的项目清单、部署边界和当前插件状态已与代码不一致

**文件**

- `README.md:79`
- `README.md:102`
- `README.md:105`
- `README.md:321`
- `121MES.SamplePlugin/README.md:78`
- `121MES.SamplePlugin/README.md:141`
- `121MES.App/121MES.App.csproj:16`
- `121MES.App/121MES.App.csproj:19`
- `121MES.App/121MES.App.csproj:22`
- `121MES.Next.sln:24`

**当前职责**

README 是项目结构、插件创建和构建运行的主要入口文档；SamplePlugin README 是复制
插件模板时的操作说明。

**问题原因**

- README 写“当前解决方案共有五个项目”，实际有七个项目。
- README 的项目引用图没有包含 DevicePlugin 和 ConfigImporter。
- README 与 SamplePlugin README 都声称新增插件时 Host 不需要增加引用，但 App
  当前确实对插件项目增加了构建/部署引用。
- README 写“当前尚无正式业务插件项目，目录只作为分类入口”，实际
  `121.Plugins/02.Device/121MES.DevicePlugin` 已是解决方案内、可部署、默认自动启动的
  技术插件。它可能仍未获准承载正式迁移业务，但不能再描述成“目录里没有插件项目”。

这些错误会直接误导新成员修改项目文件、构建顺序和生产包内容。

**建议处理**

- 把 README 的项目表改为七个解决方案项目，并单列
  `MYSocketProbe` 为“解决方案外诊断工具”。
- 在引用图中明确 App 的三个插件引用只是构建顺序和部署入口，不会加载插件类型。
- 将 DevicePlugin 描述为“已存在的技术兼容插件；正式迁移业务仍未获准在此继续扩展”，
  不要使用“尚无任何插件项目”。
- 使用一个唯一、可验证的插件接入流程；SamplePlugin README 只保留模板复制清单，
  并链接主 README 的部署规则。

## 4. P2：可以简化，但不应冒进

### P2-01：旧配置迁移代码放入 WPF Host，并通过 InternalsVisibleTo 供工具访问（已处理）

**文件**

- `tools/121MES.ConfigImporter/121MES.ConfigImporter.csproj:13`
- `tools/121MES.ConfigImporter/Program.cs:126`
- `121MES.App/Services/ConfigService.cs:138`
- `tools/121MES.ConfigImporter/LegacyConfigImporter.cs:195`

**当前职责**

ConfigImporter 通过引用整个 `121MES.App`，调用 `ConfigService` 的内部迁移方法；
`LegacyConfigImporter` 负责解析旧 SysParam、MesParam、ServerNet、PLCCom 和
UserInfo 元数据。

**问题原因**

迁移工具只需要配置读写和白名单转换，却依赖 WPF WinExe 和 Host 的插件构建图。
`InternalsVisibleTo` 成为跨项目实现访问通道，工具输出也会携带与迁移无关的 App、
插件和 WPF 运行时内容。这是工具与 Host 的职责交叉。

**建议处理**

- 优先把已有的 `LegacyConfigImporter`、`LegacyConfigImportResult` 及相关白名单
  移到 ConfigImporter 项目内，避免新增抽象。
- `ConfigService` 只保留通用 JSON 配置读写；如果迁移工具需要复用，应由工具自己
  持有一个小的配置读写实现，或后续经单独评审再提取非 WPF 公共库。
- 如果暂时不动代码，至少在 README 中标明该工具引用 Host 是迁移期技术债。

**整改结果**

`LegacyConfigImporter`、导入结果和字段引用类型已移到
`tools/121MES.ConfigImporter`；App 不再向 ConfigImporter 开放内部类型。

### P2-02：ComUnitRegistry 与 PlcPort 重复维护通讯单元顺序执行职责

**文件**

- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/ComUnitRegistry.cs:6`
- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/ComUnitRegistry.cs:91`
- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/ComUnitRegistration.cs:10`
- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/PlcPort.cs:8`
- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/PlcPort.cs:81`
- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/PlcPort.cs:239`

**当前职责**

`ComUnitRegistry` 保存通讯单元列表，并顺序执行、停止和释放它们。`PlcPort` 也保存
端口自己的通讯单元数组，在端口级 `_portGate` 内按注册顺序执行，并维护 FIFO 写回
队列。

**问题原因**

生产路径没有使用 `ComUnitRegistry`；检索结果只显示其自身和
`ComUnitRegistryTests` 使用它。当前实际端口执行由 `PlcPort` 完成，因此仓库里存在
两套“通讯单元顺序与启停”模型。后续迁移业务单元时，很容易误接到未使用的一套。

**建议处理**

- 先确认迁移设计仍需哪一个所有者。若 `PlcPort` 继续作为端口级串行边界，应退役
  `ComUnitRegistry` 和 `ComUnitRegistration`，保留 `IPlcCommunicationUnit` 作为
  通讯单元扩展点。
- 若最终选择 Registry，则让 `PlcPort` 复用该 Registry，不能同时保留两套执行模型。
- 不建议在没有明确迁移用途时继续为 Registry 增加功能。

### P2-03：IPluginService 是 Host 内部接口，却放在插件公共 Contracts 中（已处理）

**文件**

- `121MES.App/Services/IPluginService.cs:65`
- `121MES.App/Services/Plugins/PluginManager.cs:12`
- `121MES.App/Services/AppStartupService.cs:208`
- `121MES.App/ViewModels/MainWindowViewModel.cs:24`

**当前职责**

`IPluginService` 提供 Host 界面所需的插件查询、启停、移除、重新注册和状态通知。
唯一生产实现是 `PluginManager`。

**问题原因**

插件项目没有使用此接口。它放在 Contracts 后，表面像是插件公共能力，实际包含
`AddPlugin`、`DeactivateLoadedPlugin`、`RemovePluginAsync` 等 Host 管理动作。
这会扩大公共契约心智模型，也容易让插件误以为可以操作其他插件的生命周期。

**建议处理**

- 将其保留为 UI 与 PluginManager 的接口，但移到 App 项目命名空间并设为当前程序集
  可见；测试通过现有 `InternalsVisibleTo` 访问。
- Contracts 中只保留插件真正会消费的 `IPlugin`、`IPluginContext`、
  `IConfigService`、`ILogService` 等边界。
- 如果需要界面层独立程序集，再单独评审接口所在层，不要顺手增加抽象。

**整改结果**

`IPluginService`、`PluginStatus` 和 `PluginStatusChangedEventArgs` 已移动到
`121MES.App/Services/IPluginService.cs` 并收为 App 内部类型；Contracts 不再暴露
Host 插件管理能力。

### P2-04：插件状态和错误信息在注册表、菜单项、菜单 ViewModel 三层重复镜像（已处理）

**文件**

- `121MES.App/Services/Plugins/PluginRegistry.cs:404`
- `121MES.App/Services/Plugins/PluginRegistry.cs:407`
- `121MES.App/ViewModels/PluginMenuItemViewModel.cs:39`
- `121MES.App/ViewModels/PluginMenuItemViewModel.cs:55`
- `121MES.App/ViewModels/PluginMenuViewModel.cs:104`
- `121MES.App/ViewModels/PluginMenuViewModel.cs:207`
- `121MES.App/Views/MainWindow.xaml:42`

**当前职责**

`PluginRegistration` 保存权威状态和错误；`PluginMenuItemViewModel` 镜像为可观察
属性；`PluginMenuViewModel` 又为当前选中项复制
`SelectedPluginStatus/StatusText/Error/ErrorMessage`。

**问题原因**

同一个状态需要经过注册事件、菜单项刷新、选中项刷新三条路径同步，并存在多个
手写刷新入口。状态合法组合、错误摘要和 UI 文本都分散在两层 ViewModel 中，新增
状态或改变刷新顺序时容易遗漏。该问题不是运行错误，但明显增加了维护复杂度。

**建议处理**

- 增加并暴露 `SelectedMenuItem`，让 XAML 绑定
  `SelectedMenuItem.Name/StatusText/ErrorMessage`，删除菜单 ViewModel 中对应的
  `SelectedPluginStatus/SelectedPluginStatusText/SelectedPluginError/
  SelectedPluginErrorMessage` 镜像。
- 启停命令仍可根据 `SelectedMenuItem.Status` 计算，不再维护第二份状态。
- 此调整必须保留现有 UI 自动化测试和 Dispatcher 时序测试。

**整改结果**

菜单现在只保留 `SelectedMenuItem`，XAML 直接绑定菜单项的名称、状态和错误摘要；
启动、停止、移除命令直接根据选中项计算 CanExecute，不再维护第二层选中状态和
四个状态文本属性。

### P2-05：LegacyConfigImporter 单类承担五类旧配置格式和全部归一化规则

**文件**

- `tools/121MES.ConfigImporter/LegacyConfigImporter.cs`
- 主要职责入口：`tools/121MES.ConfigImporter/LegacyConfigImporter.cs:162`
- INI 解析：`tools/121MES.ConfigImporter/LegacyConfigImporter.cs:1253`

**当前职责**

一个静态类同时负责 SysParam.ini、MesParam.xml、ObtainProcessParData.ini、
ServerNet.xml、PLCCom.ini、UserInfo.ini 元数据读取，并维护大量字段白名单、
布尔/数值/IP/列表归一化、忽略项和待确认项。

**问题原因**

文件超过 1,200 行，多个解析器和字段映射共享同一个类状态空间。当前测试充分且
迁移行为风险高，立即拆分可能反而改变错误处理顺序。但从理解和局部维护角度看，
这是仓库中最复杂的单类之一。

**建议处理**

- 暂不在纯整理任务中拆分。
- 下一次必须修改某个旧格式解析规则时，按“已有文件格式”拆成独立解析器，保持
  `LegacyConfigImporter.Read` 作为组合入口；这是移动现有职责，不是新增业务抽象。
- 拆分前先以现有测试和 S0 映射文档锁定行为。

### P2-06：LegacySocketServerService 体量大，并保留一个未使用的 _options 字段

**文件**

- `121.Plugins/02.Device/121MES.DevicePlugin/Socket/LegacySocketServerService.cs:33`
- `121.Plugins/02.Device/121MES.DevicePlugin/Socket/LegacySocketServerService.cs:119`
- `121.Plugins/02.Device/121MES.DevicePlugin/Socket/LegacySocketServerService.cs:253`

**当前职责**

一个服务类同时承担旧 DLL 启动重试、反射字段验证、BinaryFormatter 开关租约、
服务生命周期、客户端槽位轮询、连接事件、消息事件、数据事件、关闭清理和日志适配。

**问题原因**

文件超过 700 行，且依赖非托管兼容细节，阅读成本高。`_options` 只在启动时赋值、
停止时置空，没有读取点，是明确的冗余状态，和 `_server`、`IsRunning` 无关。

**建议处理**

- 低风险清理时删除 `_options` 字段及其两次赋值。
- 只有下一次修改 Socket 生命周期或兼容开关时，再按现有职责拆成“生命周期/反射
  兼容”“客户端监控”“事件适配”三个内部组件；不要为了缩短文件立即拆分。
- 拆分前后必须运行现有 Socket 兼容测试。

### P2-07：测试项目中重复实现日志、配置和上下文替身

**文件**

- `121MES.Tests/AppStartupServiceTests.cs:1039`
- `121MES.Tests/ConfigServiceTests.cs:661`
- `121MES.Tests/DevicePluginTests.cs:175`
- `121MES.Tests/MainWindowPluginMenuTests.cs:902`
- `121MES.Tests/MainWindowPluginMenuTests.cs:921`
- `121MES.Tests/PluginContextTests.cs:113`
- `121MES.Tests/PluginLoadSecurityTests.cs:469`
- `121MES.Tests/PluginManagerLifecycleTests.cs:1174`
- `121MES.Tests/SamplePluginTests.cs:306`
- 已有共享替身：`121MES.Tests/PlcTestDoubles.cs:6`

**当前职责**

多个测试文件各自实现静默或可记录的 `TestLogService`，并在多个文件中重复实现
`TestConfigService`；`RecordingLogService` 也有一份共享和一份局部版本。

**问题原因**

当前有 8 份 `TestLogService`、6 份 `TestConfigService`、2 份
`RecordingLogService`。部分差异有测试目的，但基础行为高度重复。修改日志或配置
接口时，要同步改多处测试替身。

**建议处理**

- 把通用 `TestLogService`、`RecordingLogService`、`TestConfigService` 放到现有
  test support 文件中。
- 只对确实需要特殊异常、线程阻塞或调用顺序的替身保留文件内私有类。
- 这是测试基础设施整理，不涉及生产抽象。

### P2-08：解决方案模型不完整，诊断工具无法由全解决方案构建覆盖

**文件**

- `121MES.Next.sln:16`
- `121MES.Next.sln:18`
- `121MES.Next.sln:20`
- `121MES.Next.sln:22`
- `121MES.Next.sln:24`
- `tools/121MES.MYSocketProbe/121MES.MYSocketProbe.csproj`
- `docs/Migration/S2/SocketCompatibilityReport.md:29`

**当前职责**

主解决方案包含 ConfigImporter，但没有包含 MYSocketProbe。该探针用于落实 S2
Socket 兼容证据。solution 只建立 `121.Plugins/02.Device` 文件夹；实际仓库中还存在
`01.Access`、`03.Integration` 至 `07.System` 空分类目录。

**问题原因**

- 全解决方案构建、恢复和静态检查不会覆盖 MYSocketProbe。
- 探针只在 S2 报告的正文中被提到，没有项目 README 或解决方案入口。
- 物理空分类目录与 solution folder 不一致本身不导致运行问题，但会让开发者误以为
  解决方案已经建好全部领域层级。

**建议处理**

- 如果探针仍是可维护证据工具，将其加入 `tools` 解决方案文件夹，并补最小使用说明。
- 如果探针只是一次性历史证据，在 S2 报告和 `tools/README` 中明确说明它不参与常规
  构建。
- 不要仅为空目录创建 solution folder；建议在实际出现首个项目时再建立对应领域
  solution folder。

### P2-09：DevicePlugin 对三份托管 DLL 同时使用 Private 复制和额外部署项

**文件**

- `121.Plugins/02.Device/121MES.DevicePlugin/121MES.DevicePlugin.csproj:27`
- `121.Plugins/02.Device/121MES.DevicePlugin/121MES.DevicePlugin.csproj:31`
- `121.Plugins/02.Device/121MES.DevicePlugin/121MES.DevicePlugin.csproj:35`
- `121.Plugins/02.Device/121MES.DevicePlugin/121MES.DevicePlugin.csproj:42`
- `121.Plugins/02.Device/121MES.DevicePlugin/121MES.DevicePlugin.csproj:48`
- `121.Plugins/02.Device/121MES.DevicePlugin/121MES.DevicePlugin.csproj:50`
- `build/PluginDeployment.targets:20`
- `build/PluginDeployment.targets:37`

**当前职责**

MYSocket、PLC、TwinCAT.Ads 作为 `Private=true` 的托管引用会进入
`RuntimeCopyLocalItems`；同时又把相同文件加入
`PluginDeploymentAdditionalFiles`，后者在部署目标中再次被收集。

**问题原因**

同一部署路径由两个 MSBuild 通道共同维护，后续很容易只修改其中一处。`TcAdsDll.dll`
作为原生文件确实需要额外部署，但三份托管引用是否也需要额外项应先验证。

**建议处理**

- 保留托管引用的正常 `Private=true` 复制和部署目标中的
  `RuntimeCopyLocalItems`。
- 仅对未自动进入运行时复制项的 `TcAdsDll.dll` 使用
  `PluginDeploymentAdditionalFiles`；先通过构建后的部署清单验证，再删除重复项。
- 不改变 DLL 文件、版本或插件包目录结构。

### P2-10：文档包含多处可验证的陈旧事实和重复规则

**文件**

- `README.md:905`
- `121MES.App/Services/FileLogService.cs:14`
- `121MES.App/Services/FileLogService.cs:284`
- `121MES.SamplePlugin/README.md:146`
- `docs/Migration/MigrationOverview.md:118`
- `docs/Migration/MigrationProgress.md:51`
- `docs/Architecture/插件后台任务与通讯服务开发规范.md:187`

**当前职责**

README、SamplePlugin README、迁移进展和架构规范分别指导接入、迁移和后台任务开发。

**问题原因**

- README 写日志路径为 `Logs/yyyy-MM-dd.log`；实际是
  `Logs/yyyy-MM-dd/<机器编号_>系统日志_yyyyMMdd.csv`。
- SamplePlugin README 要求 `plugin.json`、入口 DLL、`PluginPackageName` 三者完全
  一致；实际 SamplePlugin 的名称是 `121MES.SamplePlugin.dll` 和
  `SamplePlugin`，主 README 也正确说明加载器不强制三者同名。
- 迁移文档仍写 `121.Plugins` 只有分类目录和 `.gitkeep`，与 DevicePlugin 已存在不符。
- 架构规范示例使用 `StopAsync(CancellationToken)`，当前 `IPlugin` 是
  `StopAsync()`；虽然文档有“以当前接口为准”的说明，但示例仍容易误导。
- README 与架构规范大面积重复背景任务、Dispatcher、停止等待和 MVVM 说明。

**建议处理**

- 主 README 作为接入入口；架构规范作为唯一生命周期/通讯规范；SamplePlugin README
  只保留复制步骤和模板差异，不复制整段规则。
- 修正日志路径、三者命名规则、DevicePlugin 现状和 `StopAsync` 签名。
- 对迁移文档增加“历史阶段”标记，或只更新仍然作为当前状态的段落。

### P2-11：仓库根部保留了无源码的 `.s2-02-plc-probe` 构建残留

**文件/目录**

- `.s2-02-plc-probe/`
- `.s2-02-plc-probe/bin/`
- `.s2-02-plc-probe/obj/`

**当前职责**

当前只剩被 `.gitignore` 中的 `bin/`、`obj/` 规则忽略的构建文件；没有 `.csproj`、
源代码或解决方案项。

**问题原因**

这是无源码的隐藏残留目录，开发者扫描仓库时会把旧的 `PLCProbe` 产物误认为当前
工具或有效项目。其内容不属于幂等构建源。

**建议处理**

- 确认其中没有仍需追溯的诊断输出后，删除整个隐藏目录。
- 若 PLC 探针证据仍有价值，将可复现源码放入现有 `tools` 项目并纳入解决方案或
  在报告中明确说明，不再保留孤立 `bin/obj`。

## 5. P3：风格偏好或有意设计，不建议处理

### P3-01：一两个类型的小目录

**文件/目录**

- `121MES.Contracts/Configuration/IConfigService.cs`
- `121MES.Contracts/Logging/ILogService.cs`
- `121.Plugins/02.Device/121MES.DevicePlugin/Logging/PluginContextLogService.cs`
- `121MES.SamplePlugin/ViewModels/SamplePluginViewModel.cs`
- `121MES.SamplePlugin/Views/SamplePluginView.xaml`

**当前职责**

这些目录分别表达配置、日志、插件 UI 等清晰边界，每处当前只有一至两个文件。

**问题原因**

文件数少会让目录看起来偏细，但没有多层嵌套或空壳，命名空间与职责明确。

**建议处理**

保持现状。不要为了减少目录数量把配置、日志或 MVVM 文件合并到其他职责目录。

### P3-02：空分类目录和 Models/Services 占位目录

**文件/目录**

- `121.Plugins/01.Access/.gitkeep`
- `121.Plugins/03.Integration/.gitkeep`
- `121.Plugins/04.Production/.gitkeep`
- `121.Plugins/05.Quality/.gitkeep`
- `121.Plugins/06.Operations/.gitkeep`
- `121.Plugins/07.System/.gitkeep`
- `121.Plugins/02.Device/121MES.DevicePlugin/Models/.gitkeep`
- `121.Plugins/02.Device/121MES.DevicePlugin/Services/.gitkeep`

**当前职责**

根分类目录用于提前固化业务领域；DevicePlugin 下的 Models/Services 为后续设备模型和
服务预留位置。

**问题原因**

这些目录当前没有代码，增加视觉噪声，但不产生程序集、构建项或运行职责。

**建议处理**

- 业务领域目录暂时保留，因为它们已写入架构文档，属于明确的分类约定。
- DevicePlugin 的 `Models`、`Services` 如果在下一阶段仍无内容，可删除；不要在空目录
  中提前创建文件。
- `121.Plugins/02.Device/.gitkeep` 已无占位意义，可在单独清理提交中删除。此级为
  P3，不值得单独做一次改动。

### P3-03：多组“薄包装”和单一生产实现接口，但多数有明确边界价值

**文件**

- `121MES.App/Services/PluginContext.cs`
- `121.Plugins/02.Device/121MES.DevicePlugin/Logging/PluginContextLogService.cs`
- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/LegacyPlcClientFactory.cs`
- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/IPlcClient.cs`
- `121.Plugins/02.Device/121MES.DevicePlugin/Plc/IPlcCommunicationUnit.cs`

**当前职责**

`PluginContext` 和 `PluginContextLogService` 是 Host 与插件之间的适配边界；
`LegacyPlcClientFactory` 隔离旧 PLC 驱动创建；`IPlcClient` 和
`IPlcCommunicationUnit` 是驱动/通讯单元测试接缝和后续实现边界。

**问题原因**

生产实现数量少，简单看像是包装；但删除后会增加 Host/Plugin 直接耦合，或使旧驱动
无法替换和测试。

**建议处理**

不要仅为减少类型数量而删除。`IPlcCommunicationUnit` 当前尚无生产具体实现，下一阶段
若决定不迁移通讯单元，再与 P2-02 一并重新评估；在此之前保留。

### P3-04：SamplePluginBase 只有一个具体子类，TestPlugins 也有多个相似生命周期类

**文件**

- `121MES.SamplePlugin/ExamplePlugin.cs:13`
- `121MES.SamplePlugin/ExamplePlugin.cs:207`
- `121MES.TestPlugins/LifecycleTestPlugins.cs:10`
- `121MES.TestPlugins/LifecycleTestPlugins.cs:237`
- `121MES.TestPlugins/LifecycleTestPlugins.cs:313`
- `121MES.TestPlugins/LifecycleTestPlugins.cs:404`

**当前职责**

SamplePluginBase 是供复制到新插件的模板基类；TestPlugins 中特殊类用于制造不同的
启动、停止、后台异常和取消时序。

**问题原因**

确实存在相似生命周期代码，但 Sample base 的教学/复制价值和测试类的故意差异高于
去重收益。跨插件共享生命周期基类还会破坏当前插件边界。

**建议处理**

保持现状。只允许在同一测试项目内复用测试辅助代码，不把这套基类提升为公共插件框架。

### P3-05：多个 csproj 重复 TargetFramework、Nullable 和 ImplicitUsings

**文件**

- `121MES.App/121MES.App.csproj`
- `121MES.Contracts/121MES.Contracts.csproj`
- `121MES.SamplePlugin/121MES.SamplePlugin.csproj`
- `121MES.TestPlugins/121MES.TestPlugins.csproj`
- `121MES.Tests/121MES.Tests.csproj`
- `121.Plugins/02.Device/121MES.DevicePlugin/121MES.DevicePlugin.csproj`
- `tools/121MES.ConfigImporter/121MES.ConfigImporter.csproj`
- `tools/121MES.MYSocketProbe/121MES.MYSocketProbe.csproj`

**当前职责**

每个项目独立声明目标框架和常用编译属性。

**问题原因**

公共属性有重复，但只有八个项目；显式配置便于单项目构建，当前没有实际维护困难。

**建议处理**

暂不增加 `Directory.Build.props`。如果项目数明显增长，或必须统一升级目标框架时再
集中化。

### P3-06：build 目录中的验收截图未被任何构建或文档引用

**文件**

- `build/acceptance-smoke.png`

**当前职责**

截图展示一次 121MES 主窗口和插件菜单的验收状态。

**问题原因**

`build` 目录的主要职责是共享 MSBuild 目标；截图不被构建消费，也没有在文档中引用，
且截图中的插件列表可能随构建配置变化而过期。

**建议处理**

保留在 `build` 不影响运行。如果它仍要作为证据，移动到 `docs` 的证据目录并在验收
文档中引用；如果没有证据价值，可在独立清理中删除。

## 6. 明确不建议做的简化

- 不合并 `AppStartupService` 与 `PluginLifecycleService`：前者管应用根生命周期和
  全局超时，后者管单插件状态机。
- 不合并 `PluginManager`、`PluginRegistry`：前者协调发现/加载/注册，后者是并发
  注册状态容器。
- 不删除 `PluginContext` 或 `PluginContextLogService`：它们是 Host/Plugin 边界和
  日志适配，而不是业务包装。
- 不把 `IPlcClient`、`IPlcClientFactory` 删除后让 `PlcConnectionService` 直接依赖
  旧驱动：会降低可测试性并扩大旧 DLL 耦合面。
- 不把 SamplePlugin、TestPlugins 或 DevicePlugin 合并成一个插件项目。
- 不在本轮把多个“不同职责类”为了减少文件数量而合并。

## 7. 最小化修改计划

以下只是建议，本次未执行。

### 阶段 1：先消除 P1 运行风险

1. 在 `121MES.App.csproj` 中为 SamplePlugin、TestPlugins 增加 Debug 或显式开发配置
   条件。
2. 确保其部署目标在 Release 不写入正式 `121MES.App/Plugins`。
3. 构建 Debug、Release 两种输出，检查 Release 只包含 DevicePlugin 等正式插件。
4. 运行现有 137 项测试；测试插件改由临时测试插件目录提供时补对应验证。

### 阶段 2：修正唯一入口文档

1. 更新 `README.md`：七个解决方案项目、App 的三个构建/部署引用、DevicePlugin 现状、
   实际日志路径。
2. 更新 `121MES.SamplePlugin/README.md`：删除“三者同名”的绝对要求，改为
   “`entryAssembly` 指向实际入口 DLL，`PluginPackageName` 决定目录名”。
3. 将 README、架构规范、SamplePlugin README 中重复的生命周期规则收敛到单一文档，
   其他位置只链接。
4. 给迁移文档中的历史状态加日期或“历史结论”标记，避免和当前代码同时被当作实时事实。

### 阶段 3：低风险清理

1. 删除 `LegacySocketServerService._options`。
2. 先确认 DevicePlugin 对 MYSocket、PLC、TwinCAT.Ads 的运行时复制项，再移除重复的
   `PluginDeploymentAdditionalFiles`，原生 `TcAdsDll.dll` 保持显式部署。
3. 决定 MYSocketProbe 是解决方案内工具还是历史证据；按决定更新 `.sln` 或文档。
4. 确认 `.s2-02-plc-probe` 无遗留证据后，单独清理该隐藏构建残留。

### 阶段 4：需要改到对应代码时再做

1. 若通讯单元迁移继续使用 Port 路径，退役未使用的 `ComUnitRegistry` 和
   `ComUnitRegistration`。
2. 若 UI 选中状态下一次发生变更，改为绑定 `SelectedMenuItem`，删除菜单
   ViewModel 中第二层状态镜像。
3. 若 ConfigImporter 下一次修改，移动已有旧配置解析代码出 `121MES.App`，移除
   `InternalsVisibleTo("121MES.ConfigImporter")`。
4. 若测试替身下一次修改，将通用日志/配置替身收敛到现有 test support 文件。

## 8. 验收建议

最小整改完成后至少检查：

- `dotnet build .\121MES.Next.sln -c Release` 的产物不含 SamplePlugin/TestPlugins。
- `dotnet test .\121MES.Next.sln` 全部通过。
- `rg --files .\121MES.App\bin\Release -g "plugin.json"` 的结果只包含正式插件。
- README 中列出的项目数量、路径、项目引用和日志路径均能在仓库中直接核对。
- 解决方案中的项目集合与 README 的“解决方案项目”和“解决方案外工具”两栏一致。
- 删除任一空目录、字段或测试替身前，都有对应构建/测试结果作为依据。
