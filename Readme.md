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

- `IPlugin`：提供唯一 `Id`、插件名称 `Name`、创建 WPF 界面，以及基于 `Task` 的异步启动和停止；启动支持 `CancellationToken`
- `IPluginContext`：仅提供普通日志、错误日志、读取配置和保存配置
- 上下文实现：`Mes121.App.Services.PluginContext`，内部调用 `ILogService` 和 `IConfigService`

## 插件管理器

- 实现：`Mes121.App.Services.PluginManager`
- 插件目录：程序目录下的 `Plugins`，递归扫描其中的 DLL
- 加载条件：插件类型必须实现 `IPlugin`，并具有公共无参构造函数
- 注册规则：插件 `Id` 必须唯一且不能为空；重复或无效 `Id` 会记录错误并跳过
- 容错：单个 DLL 或插件加载失败不会影响其他插件
- 查询：使用 `GetAllPlugins()` 查询全部插件，使用 `GetPluginById(string id)` 按 Id 查询
- 启动与停止：使用 `StartPluginAsync(id)`、`StopPluginAsync(id)` 和 `StopAllPluginsAsync()`
- 状态查询：使用 `GetPluginStatus(id)` 或 `GetAllPluginStatuses()` 获取插件状态
- 状态值：`Loaded`、`Starting`、`Running`、`Stopping`、`Stopped`、`Faulted`
- 启动状态：`Loaded`、`Stopped` 或 `Faulted` → `Starting` → `Running`；失败时进入 `Faulted`
- 停止状态：`Running` 或 `Faulted` → `Stopping` → `Stopped`；停止失败时保持 `Faulted`
- 并发控制：每个插件使用独立异步门控，重复启动不会再次执行插件启动方法
- 重复操作：重复启动和重复停止均安全，不会产生重复后台任务或异常
- 停止后台任务：管理器保存启动取消令牌，停止时先取消令牌，再等待 `StopAsync()` 完成
- 错误保留：使用 `GetPluginError(id)` 获取最近一次启动或停止失败详情，成功后会清除
- 停止容错：单个插件停止失败不会阻止其他插件停止
- 停止顺序：`StopAllPluginsAsync()` 按 Id 排序逐个停止，并等待每个插件后台任务退出
- 日志：加载、状态变化、启动和停止失败均写入公共日志服务
- 加载上下文：使用非 Collectible 的独立 `AssemblyLoadContext`，当前不支持热卸载
- 停止语义：停止只改变运行状态，不卸载 DLL、不移除插件注册；当前不支持热卸载

```csharp
var manager = new PluginManager(logger);
manager.LoadPlugins();

var plugins = manager.GetAllPlugins();
var plugin = manager.GetPluginById("plugin-id");
await manager.StartPluginAsync("plugin-id");
var status = manager.GetPluginStatus("plugin-id");
await manager.StopAllPluginsAsync();
```

## 主窗口插件界面

- 左侧插件菜单使用 `ListBox` 绑定已加载插件，显示名称来自 `IPlugin.Name`
- 右侧使用 `ContentControl` 显示当前插件的 `CreateView()` 界面
- 启动时自动加载插件并自动选中第一个插件
- 插件界面按插件实例缓存，切换回来时不会重复创建界面
- 插件返回空界面或未实现界面时显示占位提示；创建异常会写入日志
- 切换插件只改变右侧内容，不调用 `StartAsync()` 或 `StopAsync()`，不会影响插件后台任务
- 顶部显示当前插件状态和最近一次错误信息
- “停止插件”按钮停止当前插件；“移除界面”按钮仅在插件成功停止后可用
- 移除界面只删除当前插件的界面缓存，不影响其他插件界面或后台任务
- 主窗口和 ViewModel 只依赖 `IPlugin` 公共契约，不引用具体插件项目或设备、MES 业务类

## 示例插件

- 项目：`121MES.SamplePlugin`
- 插件类：`Mes121.SamplePlugin.ExamplePlugin`
- 唯一 Id：`sample.plugin`
- 菜单名称：`示例插件`
- 界面：`Mes121.SamplePlugin.Views.SamplePluginView`
- 启动和停止：使用异步接口实现，不包含设备或 MES 业务，也不自动启动
- 构建后自动部署到主程序输出目录的 `Plugins\SamplePlugin`
- 部署文件：`121MES.SamplePlugin.dll` 和 `121MES.SamplePlugin.deps.json`

测试插件项目 `121MES.TestPlugins` 提供多个启停场景，测试覆盖：

- 多插件并行启动与停止
- 重复启动和重复停止
- 启动失败、停止失败及异常日志
- `Starting`、`Stopping` 等中间状态
- 停止全部插件时的失败隔离
- 插件停止时等待后台任务退出
- 主窗口插件菜单自动显示、界面切换、无界面提示及界面缓存
- 启动 A、启动 B、停止 A 后，B 保持运行且 A 的后台任务退出
- 停止失败时保留错误信息，成功后只移除指定插件的界面引用

插件依赖按以下规则解析：

- `121MES.Contracts` 始终复用主程序加载的同一程序集，不在插件上下文中重复加载
- 第三方托管依赖和原生依赖通过 `AssemblyDependencyResolver` 从插件自身目录及 `.deps.json` 解析
- 未在插件目录解析到的框架和 WPF 程序集回落至默认加载上下文，不应复制到插件目录
- 每个插件使用独立加载上下文，因此建议按插件子目录发布，避免依赖版本冲突

```text
Plugins/
  PluginA/
    PluginA.dll
    PluginA.deps.json
    PluginA 的第三方依赖
  PluginB/
    PluginB.dll
    PluginB.deps.json
    PluginB 的第三方依赖
```
