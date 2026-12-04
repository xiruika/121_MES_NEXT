# 121MES.Next

## 公共日志服务

- 接口：`Mes121.Contracts.Logging.ILogService`
- 实现：`Mes121.App.Services.FileLogService`
- 日志目录：程序目录下的 `Logs`，首次写入时自动创建
- 日志文件：按日期保存为 `yyyy-MM-dd.log`
- 支持：普通信息、错误、异常对象及多任务并发写入
- 容错：目录创建或日志写入失败不会影响主程序运行

```csharp
using var logger = new FileLogService();

logger.Info("任务开始");
logger.Error("任务执行失败", exception);
```

## 基础配置服务

- 接口：`Mes121.Contracts.Configuration.IConfigService`
- 实现：`Mes121.App.Services.ConfigService`
- 配置文件：程序目录下的 `Config\settings.json`，目录不存在时自动创建
- 支持：读取字符串、保存字符串、读取不存在时返回默认值
- 容错：读写失败会记录日志，不会导致程序崩溃
- 配置每次从磁盘读取，不使用全局静态变量保存

```csharp
var value = configService.GetString("SystemName", "默认名称");
configService.SaveString("SystemName", "121MES 制造执行系统");
```

## 插件公共接口

- `IPlugin`：提供唯一 `Id`、插件名称 `Name`、`AutoStart`、创建 WPF 界面，以及基于 `Task` 的异步启动和停止；启动支持 `CancellationToken`
- `IPluginContext`：仅提供普通日志、错误日志、读取配置和保存配置
- 上下文实现：`Mes121.App.Services.PluginContext`，内部调用 `ILogService` 和 `IConfigService`

## 插件管理器

- 实现：`Mes121.App.Services.PluginManager`
- 插件目录：程序目录下的 `Plugins`；只扫描直属插件包目录，不递归扫描依赖 DLL
- 入口识别：每个插件包通过 `plugin.json` 的 `entryAssembly` 指定唯一入口 DLL；兼容旧包时只接受与唯一 `.deps.json` 同名的 DLL
- 加载条件：入口 DLL 中的插件类型必须实现 `IPlugin`，并具有公共无参构造函数
- 重复检测：重复插件目录、重复入口程序集、重复插件 `Id` 和重复插件实例都会被明确拒绝并记录错误
- 注册规则：插件 `Id` 必须唯一且不能为空；一个入口的插件实例会先完成创建和初始化，再批量提交注册，不会留下半注册状态
- 容错：单个插件包或插件类型加载失败不会影响其他插件包
- 错误信息：依赖加载失败会记录缺少的程序集、插件目录、入口 DLL 和失败阶段
- 查询：使用 `GetAllPlugins()` 查询全部插件，使用 `GetPluginById(string id)` 按 Id 查询
- 启动与停止：使用 `StartPluginAsync(id)`、`StopPluginAsync(id)` 和 `StopAllPluginsAsync()`
- 活动增删：使用 `RemovePluginAsync(id)` 停止并注销插件，使用 `AddPlugin(plugin)` 重新注册为 `Loaded`
- 状态查询：使用 `GetPluginStatus(id)` 或 `GetAllPluginStatuses()` 获取插件状态
- 状态值：`Loaded`、`Starting`、`Running`、`Stopping`、`Stopped`、`Faulted`
- 启动状态：`Loaded`、`Stopped` 或 `Faulted` → `Starting` → `Running`；失败时进入 `Faulted`
- 停止状态：`Running` 或 `Faulted` → `Stopping` → `Stopped`；停止失败时保持 `Faulted`
- 并发控制：每个插件使用独立异步门控，重复启动不会再次执行插件启动方法
- 重复操作：重复启动和重复停止均安全，不会产生重复后台任务或异常
- 取消令牌分离：调用方启动令牌只控制本次启动等待；管理器为每次运行创建独立运行令牌，停止时先取消运行令牌，再等待 `StopAsync()` 完成
- 启动失败清理：启动异常或启动操作取消时，管理器取消运行令牌并调用 `StopAsync()`；确认停止成功后才释放运行令牌源
- 错误保留：使用 `GetPluginError(id)` 获取最近一次启动或停止失败详情，成功后会清除
- 停止容错：单个插件停止失败不会阻止其他插件停止
- 停止顺序：`StopAllPluginsAsync()` 按 Id 排序逐个停止，并等待每个插件后台任务退出
- 日志：加载、状态变化、启动和停止失败均写入公共日志服务
- 加载上下文：每个入口 DLL 使用非 Collectible 的独立 `AssemblyLoadContext`，当前不支持热卸载
- Contracts 共享：只返回 Host 已加载的 Contracts 实例，并校验名称、版本、区域性和公钥标记；不兼容时拒绝加载
- 依赖隔离：插件私有依赖只从插件包或 `.deps.json` 解析；只有 .NET/WPF 共享框架程序集允许回落到默认上下文
- 停止语义：停止只改变运行状态，不卸载 DLL、不移除插件注册；移除活动插件并重新添加也不尝试热卸载 DLL

```csharp
var manager = new PluginManager(logger);
manager.LoadPlugins();

var plugins = manager.GetAllPlugins();
var plugin = manager.GetPluginById("plugin-id");
await manager.StartPluginAsync("plugin-id");
var status = manager.GetPluginStatus("plugin-id");
await manager.StopAllPluginsAsync();
```

## 插件自动启动（AutoStart）

- `IPlugin.AutoStart` 表示插件是否需要在主程序启动后由宿主自动启动
- 默认规则：常驻后台采集插件和设备通信插件根据实际需求返回 `true`；仅供用户操作的界面插件和系统设置界面返回 `false`
- 当前示例插件中，模拟常驻后台任务的 `sample.plugin` 为 `true`，界面示例 `sample.plugin.b`、`sample.plugin.c` 为 `false`
- 配置覆盖：在 `Config/settings.json` 中使用 `Plugins.AutoStart.<插件Id>` 的字符串值 `"true"` 或 `"false"` 覆盖插件默认值
- 配置缺失：使用 `IPlugin.AutoStart` 的默认值
- 配置无效：记录错误并使用 `IPlugin.AutoStart` 的默认值
- 启动流程：Host 完成基础初始化并调用 `LoadPlugins()` 创建、初始化插件后，主窗口继续显示，`PluginManager.StartAutoStartPluginsAsync()` 在后台按插件 Id 顺序逐个启动自动启动候选
- 失败隔离：单个插件自动启动失败时记录错误并进入 `Faulted`，不会阻止其他插件启动，也不会阻止主界面显示
- 重复启动：已经处于 `Starting` 或 `Running` 的插件不会再次执行 `StartAsync()`
- 显示独立：自动启动只改变运行状态；切换、隐藏或重新选择插件界面不会调用 `StartAsync()` 或 `StopAsync()`
- 手动启动：`AutoStart=false` 的插件仍可通过 `StartPluginAsync(id)` 手动启动
- 关闭流程：程序退出时先取消并等待尚未完成的自动启动批次，再调用 `StopAllPluginsAsync()` 停止全部插件

例如仅覆盖 `sample.plugin`：

```json
{
  "Plugins.AutoStart.sample.plugin": "false"
}
```

## 主窗口插件界面

- 左侧插件菜单使用 `ListBox` 绑定已加载插件，显示名称来自 `IPlugin.Name`
- 右侧 `ContentControl` 绑定 `PluginContents`，可同时显示多个已加载插件界面
- 启动时自动为所有插件调用 `CreateView()` 并加入 `PluginContents`
- 插件界面按插件实例缓存，已存在的界面不会重复创建
- 插件返回空界面或未实现界面时显示占位提示；创建异常会写入日志
- 切换插件只改变右侧内容，不调用 `StartAsync()` 或 `StopAsync()`，不会影响插件后台任务
- 顶部显示当前插件状态和最近一次错误信息
- “停止插件”按钮停止当前插件；“移除界面”按钮先确保插件停止，再从 `PluginContent` 删除界面并注销插件活动功能
- 移除界面后会保留左侧菜单和已加载 DLL，但 `PluginManager` 不再返回该插件，也不影响其他插件
- 移除状态保存到 `Config/settings.json` 的 `Plugins.DisabledIds`，再次启动程序时保留左侧菜单，但插件活动注册会被停用且不自动加入 `PluginContent`
- 再次点击左侧对应插件，会清除移除状态、重新注册插件功能、恢复为 `Loaded` 状态并重新创建界面；后台任务不会自动启动
- 主窗口和 ViewModel 只依赖 `IPlugin` 公共契约，不引用具体插件项目或设备、MES 业务类

## 示例插件

- 项目：`121MES.SamplePlugin`
- 插件类：`ExamplePlugin`、`ExamplePluginB`、`ExamplePluginC`
- 唯一 Id：`sample.plugin`、`sample.plugin.b`、`sample.plugin.c`
- 菜单名称：`示例插件`、`示例插件 B`、`示例插件 C`
- 界面：三个插件共用 `SamplePluginView`，显示不同标题和说明
- 自动启动：`ExamplePlugin`/`sample.plugin` 模拟常驻后台任务并默认自动启动；`ExamplePluginB`、`ExamplePluginC` 仅作为界面示例，默认不自动启动
- 启动和停止：使用异步接口实现，不包含设备或 MES 业务
- 构建后自动部署到主程序输出目录的 `Plugins\SamplePlugin`
- 部署文件：`plugin.json`、`121MES.SamplePlugin.dll`、`121MES.SamplePlugin.deps.json` 和 `CommunityToolkit.Mvvm.dll`

测试插件项目 `121MES.TestPlugins` 提供多个启停场景，测试覆盖：

- 多插件并行启动与停止
- 重复启动和重复停止
- 启动失败、停止失败及异常日志
- `Starting`、`Stopping` 等中间状态
- 停止全部插件时的失败隔离
- 插件停止时等待后台任务退出
- 主窗口插件菜单自动显示、界面切换、无界面提示及界面缓存
- 启动 A、启动 B、停止 A 后，B 保持运行且 A 的后台任务退出
- 停止失败时保留错误信息和插件注册，成功后才移除指定插件的活动注册和界面引用
- 所有插件界面同时加入 `PluginContent`，可观察到多个插件 UI
- 移除 A 后 A 的功能和注册被移除，菜单仍保留；再次点击 A 会以 `Loaded` 状态重新注册并加入界面
- 移除 A 后重启程序，A 的菜单仍保留但不会出现在 `PluginContent`；再次添加后才恢复自动显示
- 同一示例程序集中的三个插件可以同时加载、显示和独立移除
- `AutoStart=true` 插件自动启动、`AutoStart=false` 插件保持未启动、失败隔离、重复自动启动幂等、配置覆盖及无效配置回退
- 自动启动插件可手动再次调用启停接口，界面切换不影响后台任务，程序关闭时全部插件被停止并等待后台任务退出
- 正常插件加载、重复注册拒绝、依赖 DLL 不作为入口、缺失依赖诊断、Contracts 实例共享和失败隔离

插件依赖按以下规则解析：

- `121MES.Contracts` 始终复用主程序加载的同一程序集，不在插件上下文中重复加载
- 第三方托管依赖和原生依赖通过 `AssemblyDependencyResolver` 从插件自身目录及 `.deps.json` 解析，且解析结果不能越过插件包目录
- 未在插件目录解析到的框架和 WPF 程序集回落至默认加载上下文，不应复制到插件目录；其他缺失的私有依赖直接报错
- 每个插件使用独立加载上下文，因此建议按插件子目录发布，避免依赖版本冲突

```text
Plugins/
  PluginA/
    plugin.json
    PluginA.dll
    PluginA.deps.json
    PluginA 的第三方依赖
  PluginB/
    plugin.json
    PluginB.dll
    PluginB.deps.json
    PluginB 的第三方依赖
```

`plugin.json` 格式：

```json
{
  "entryAssembly": "PluginA.dll"
}
```
