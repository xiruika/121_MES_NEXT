# 121MES.Next 插件开发指南

本文面向第一次参与本项目的 C#/WPF 开发者。目标是：

- 看懂宿主和插件是如何连接起来的。
- 复制现有示例，独立新建一个插件。
- 不改 `121MES.App` 的源码，也能让宿主发现、显示和启停插件。
- 会编译、部署并运行项目测试。

本文所有代码都以当前仓库中的 `121MES.Contracts`、`121MES.App`、
`121.Plugins/99.Examples/Sample` 和 `tests/121MES.Tests` 为基准。新增的正式业务
插件统一放在 `121.Plugins/<业务领域>/<插件项目>/`；SamplePlugin 作为结构示例，
TestPlugins 作为测试支撑项目，二者均不属于正式业务插件。开始新插件前，建议先完整
阅读 `121.Plugins/99.Examples/Sample`。

## 1. 项目整体架构

`121MES.App` 是 WPF 宿主，负责插件发现、加载、注册、菜单展示和生命周期管理。
插件只通过 `121MES.Contracts` 中的公共接口与宿主协作。

```text
121MES.App（WPF 宿主）
├─ App.xaml.cs
│  └─ AppStartupService
│     ├─ ConfigService
│     ├─ PluginContext
│     └─ PluginManager
│        ├─ 扫描 Plugins 下一级插件目录
│        ├─ 读取 plugin.json
│        ├─ 创建插件实例并调用 Initialize(IPluginContext)
│        └─ 注册插件、启动 AutoStart 插件
├─ MainWindowViewModel
│  ├─ PluginMenuViewModel
│  └─ PluginContentViewModel
│     └─ 调用 IPlugin.CreateView()

121MES.Contracts（宿主和插件共同引用的公共契约）
└─ IPlugin、IPluginContext、日志和配置接口
```

启动顺序如下：

1. `App.OnStartup` 创建 `AppStartupService`。
2. `PluginManager.LoadPlugins()` 扫描运行目录下的 `Plugins`；
   开发构建运行目录尚未包含插件时，回退到 `121MES.App/Plugins`。
3. 每个直属子目录被视为一个插件包，并从包目录读取 `plugin.json`。
4. 宿主加载入口 DLL，创建其中可实例化的 `IPlugin` 实现。
5. 宿主调用插件的 `Initialize(IPluginContext)`，然后注册插件。
6. 主窗口创建插件菜单并默认选中第一个可用插件；宿主在选中时调用 `CreateView()`
   显示界面，之后再次切换到已显示过的插件时会复用已创建的界面。
7. 主窗口显示后，宿主异步启动 `AutoStart == true` 的插件。
8. 程序退出时，宿主调用 `StopAllPluginsAsync()` 停止全部插件。

某个插件包加载失败时，宿主会记录日志并继续加载其他插件。

## 2. 项目目录、职责与插件分类

当前仓库的源码组织如下：

```text
121MES.Next/
├─ 121MES.App/              # WPF 宿主
├─ 121MES.Contracts/        # 宿主与插件公共契约
├─ 121.Plugins/             # 插件源码
│  ├─ 02.Device/
│  │  ├─ PLC/               # PLC 独立插件
│  │  └─ Socket/            # Socket 独立插件
│  └─ 99.Examples/
│     └─ Sample/            # 示例插件
├─ tests/
│  ├─ 121MES.Tests/         # xUnit 测试
│  └─ 121MES.TestPlugins/   # 测试插件集合
├─ tools/
│  ├─ 121MES.ConfigImporter/
│  └─ 121MES.MYSocketProbe/
├─ build/                   # 共享插件部署目标
├─ docs/                    # 架构与迁移文档
├─ 121MES.Next.sln
└─ README.md
```

当前解决方案共有九个项目：

| 项目 | 职责 | 主要内容 |
| --- | --- | --- |
| `121MES.App` | WPF 宿主 | 启动、插件发现与加载、菜单、内容区域、配置、日志、插件生命周期 |
| `121MES.Contracts` | 公共契约 | `IPlugin`、`IPluginContext`、`ILogService`、`IConfigService` |
| `121.Plugins/02.Device/PLC/121MES.PlcPlugin` | PLC 独立插件 | PLC 连接、端口、通讯单元和 TwinCAT 依赖 |
| `121.Plugins/02.Device/Socket/121MES.SocketPlugin` | Socket 独立插件 | 旧 MYSocket 服务端和兼容层 |
| `121.Plugins/99.Examples/Sample/121MES.SamplePlugin` | 标准插件示例 | `ExamplePlugin`、ViewModel、View 和 `plugin.json` |
| `tests/121MES.TestPlugins` | 测试插件集合 | 用于验证加载、启停、上下文、无界面插件和异常隔离的多个 `IPlugin` 实现 |
| `tests/121MES.Tests` | xUnit 测试 | 契约、插件加载安全、生命周期、设备插件、菜单、上下文、配置和日志测试 |
| `tools/121MES.ConfigImporter` | 旧配置迁移工具 | 读取旧配置、生成新配置和迁移证据 |
| `tools/121MES.MYSocketProbe` | MYSocket 探测工具 | 验证旧 Socket 程序集和序列化兼容性 |

正式业务插件的源码统一放在 `121.Plugins/`，按领域分类：

```text
121.Plugins/
├─ 02.Device/
│  ├─ PLC/          # PlcPlugin
│  └─ Socket/       # SocketPlugin
└─ 99.Examples/
   └─ Sample/       # SamplePlugin
```

PLC 与 Socket 分别编译、部署、加载和启停，彼此不得建立项目引用。测试插件仍放在
`tests/`，示例插件固定放在 `121.Plugins/99.Examples/`。

项目引用关系如下：

```text
121MES.App
├─ 121MES.Contracts
├─ 121MES.PlcPlugin（仅构建和部署）
├─ 121MES.SocketPlugin（仅构建和部署）
├─ 121MES.SamplePlugin（仅构建和部署）
└─ 121MES.TestPlugins（仅构建和部署）

121MES.PlcPlugin
└─ 121MES.Contracts

121MES.SocketPlugin
└─ 121MES.Contracts

121MES.SamplePlugin
└─ 121MES.Contracts

121MES.TestPlugins
└─ 121MES.Contracts

tests/121MES.Tests
├─ 121MES.App
├─ 121MES.Contracts
├─ 121MES.PlcPlugin
├─ 121MES.SocketPlugin
├─ 121MES.SamplePlugin
├─ 121MES.TestPlugins
└─ 121MES.ConfigImporter

121MES.ConfigImporter
└─ 121MES.App

121.Plugins/<业务领域>/<正式插件>
└─ 121MES.Contracts
```

架构边界如下：

- `121MES.App` 只负责宿主、插件发现加载、菜单、内容承载和生命周期，不放具体业务逻辑。
- `121MES.Contracts` 只放宿主与插件之间的公共接口和契约，不放业务实现。
- 正式插件只通过 `121MES.Contracts` 与宿主交互，不引用 `121MES.App` 内部类型。
- 插件之间不得直接引用对方的项目、实现类型或内部服务。
- 新插件通过插件目录和 `plugin.json` 被发现，不需要修改 `MainWindowViewModel`，
  也不需要把插件类型硬编码到宿主菜单。
- 如果插件确实需要新的宿主能力，应单独评审是否需要扩展公共契约；
  不要把业务实现放入 Contracts。

## 3. MVVM 的使用规则

本项目使用 WPF 数据绑定和 `CommunityToolkit.Mvvm`，规则如下：

- View 是 XAML 中的 `UserControl`。
- View 的 code-behind 只负责调用 `InitializeComponent()`。
- ViewModel 负责界面状态、命令和界面操作。
- ViewModel 继承 `ObservableObject`，类声明为 `partial`。
- ViewModel 字段使用 `[ObservableProperty]`，工具包会生成对应属性。
- 方法使用 `[RelayCommand]`，工具包会生成对应命令。
- XAML 只通过 `{Binding ...}` 读取 ViewModel 的属性和命令。
- 插件实现类负责创建 View 和 ViewModel，并把 ViewModel 设置为 View 的 `DataContext`。
- 一个插件的 View 和 ViewModel 放在该插件自己的项目中，不放进宿主。
- ViewModel 需要使用所属 View 的 `Dispatcher` 更新绑定属性。
- 后台任务通过 `async/await` 和 `CancellationToken` 运行，不使用 `Thread.Sleep`。
- 后台任务不得使用 `async void` 执行长期业务循环。

当前示例 ViewModel 中的声明方式如下：

```csharp
public sealed partial class SamplePluginViewModel : ObservableObject
{
    private readonly Dispatcher _dispatcher;

    public SamplePluginViewModel(
        string title,
        string description,
        Dispatcher dispatcher)
    {
        Title = title;
        Description = description;
        _dispatcher = dispatcher
            ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public string Title { get; }

    public string Description { get; }

    [ObservableProperty]
    private string _status = "插件已加载，等待启动。";

    [ObservableProperty]
    private string _feedback = "点击按钮可验证命令和 MVVM 数据绑定。";

    [RelayCommand]
    private void PerformSampleAction()
    {
        Feedback = $"{Title}的按钮已通过 RelayCommand 调用 ViewModel。";
    }
}
```

上面的声明会生成：

- `Status` 可绑定属性。
- `Feedback` 可绑定属性。
- `PerformSampleActionCommand` 可绑定命令。

绑定完成后，不要继续在 View 的 code-behind 中写业务逻辑，也不要在 View 中直接
访问插件生命周期对象或宿主内部服务。

后台线程更新与 WPF 控件绑定的属性时，必须切回 UI 线程。示例 ViewModel 在后台
线程调用 `Dispatcher.BeginInvoke`，在 UI 线程则直接更新属性：

```csharp
if (_dispatcher.CheckAccess())
{
    ApplyStatus(status, stateVersion, requireRunningState);
    return;
}

_dispatcher.BeginInvoke(
    DispatcherPriority.DataBind,
    new Action(
        () => ApplyStatus(
            status,
            stateVersion,
            requireRunningState)));
```

插件停止时会立即清除 ViewModel 的运行标记，因此已经排队但尚未执行的运行状态
更新也会被丢弃，不会在“插件已停止”之后重新写成“正在运行”。

## 4. 插件目录结构

正式业务插件应放在 `121.Plugins/<业务领域>/` 下。带界面的插件建议使用下面的
源码结构：

```text
121.Plugins/
└─ 01.Access/
   └─ 121MES.MyPlugin/
      ├─ 121MES.MyPlugin.csproj
      ├─ MyPlugin.cs
      ├─ plugin.json
      ├─ ViewModels/
      │  └─ MyPluginViewModel.cs
      └─ Views/
         ├─ MyPluginView.xaml
         └─ MyPluginView.xaml.cs
```

当前独立保留的示例结构为：

```text
121.Plugins/99.Examples/Sample/
├─ 121MES.SamplePlugin.csproj
├─ ExamplePlugin.cs
├─ plugin.json
├─ ViewModels/
│  └─ SamplePluginViewModel.cs
└─ Views/
   ├─ SamplePluginView.xaml
   └─ SamplePluginView.xaml.cs
```

纯后台插件可以没有 `ViewModels` 和 `Views`，也不需要实现 `CreateView()`。
`tests/121MES.TestPlugins/HeadlessTestPlugin.cs` 就是一个无界面示例。

插件内部保持简单 MVVM 结构：一个插件项目负责自身 `IPlugin` 实现、ViewModel、
View 和业务处理；不建立跨插件的共享基类框架，也不把其他插件的 View 或 ViewModel
放入当前项目。

插件编译后，统一部署目录结构如下：

```text
121MES.App/Plugins/SamplePlugin/
├─ 121MES.SamplePlugin.dll
├─ 121MES.SamplePlugin.deps.json
├─ plugin.json
└─ 插件的私有运行时依赖
```

`121MES.Contracts.dll` 由宿主统一提供，不复制到插件包。不要复制源码目录中的
`bin`、`obj` 或 `.vs`。

## 5. plugin.json 格式

当前 `121.Plugins/99.Examples/Sample/plugin.json` 内容为：

```json
{
  "entryAssembly": "121MES.SamplePlugin.dll"
}
```

当前宿主的插件清单只读取一个字段：

| 字段 | 是否必需 | 说明 |
| --- | --- | --- |
| `entryAssembly` | 推荐必需 | 插件目录顶层的入口 DLL 文件名 |

规则：

- `entryAssembly` 只能是文件名，不能是绝对路径或子目录路径。
- 文件扩展名必须是 `.dll`。
- 指定的 DLL 必须位于该插件包的顶层目录。
- 插件的 `Id` 和 `Name` 不写在 `plugin.json` 中，而由 `IPlugin` 实现提供。
- 共享部署目标要求存在 `plugin.json`，因此不要依赖宿主的自动推断逻辑。
- 如果清单无效或入口 DLL 不存在，该插件包会加载失败并写入日志。

不要增加 `id`、`name` 等其他字段并期待宿主读取；当前实现没有使用这些字段。

## 6. 如何新建插件

推荐直接复制 `121MES.SamplePlugin`，不要从空项目开始。步骤如下：

1. 根据业务职责选择 `121.Plugins/` 下的领域目录。
2. 将示例复制到 `121.Plugins/<业务领域>/121MES.MyPlugin/`。
3. 删除复制目录中的 `bin`、`obj` 和 `.vs`。
4. 将项目文件重命名为 `121MES.MyPlugin.csproj`。
5. 将命名空间 `Mes121.SamplePlugin` 改为 `Mes121.MyPlugin`。
6. 将 `ExamplePlugin` 改为实际插件类名，例如 `MyPlugin`。
7. 将 `SamplePluginViewModel` 改为 `MyPluginViewModel`。
8. 将 `SamplePluginView` 改为 `MyPluginView`，并同步修改 XAML 的 `x:Class`。
9. 将 `SamplePluginBase` 重命名为自己的基类名，例如 `MyPluginBase`。
10. 修改插件 `Id` 和 `Name`，`Id` 必须全局唯一并长期稳定。
11. 修改 `PluginPackageName` 和 `plugin.json` 的 `entryAssembly`。
12. 将新项目加入 `121MES.Next.sln` 的 `121.Plugins` 和对应领域解决方案文件夹。
13. 编译插件项目，确认运行部署目录已经生成。

不要为了让插件可见而修改 `MainWindowViewModel`、PluginManager 或插件加载器；
`121MES.App` 也不需要增加对新业务插件项目的引用。

例如，把新建的插件加入解决方案并单独构建：

```powershell
dotnet sln .\121MES.Next.sln add .\121.Plugins\01.Access\121MES.MyPlugin\121MES.MyPlugin.csproj
dotnet build .\121.Plugins\01.Access\121MES.MyPlugin\121MES.MyPlugin.csproj
```

新的项目文件应与当前示例保持相同的关键设置。下面是按 `SamplePlugin` 结构改名为
`MyPlugin` 后的结果：

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <RootNamespace>Mes121.MyPlugin</RootNamespace>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <UseWPF>true</UseWPF>
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <IsPackable>false</IsPackable>
    <PluginPackageName>MyPlugin</PluginPackageName>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="CommunityToolkit.Mvvm" Version="8.4.0" />
    <ProjectReference Include="..\..\..\121MES.Contracts\121MES.Contracts.csproj">
      <Private>false</Private>
    </ProjectReference>
  </ItemGroup>

  <Import Project="..\..\..\build\PluginDeployment.targets" />

</Project>
```

关键设置不能漏掉：

- `TargetFramework` 与宿主一致，目前是 `net10.0-windows`。
- 有 WPF 界面时设置 `<UseWPF>true</UseWPF>`。
- 设置 `<EnableDynamicLoading>true</EnableDynamicLoading>`。
- `121MES.Contracts` 的引用必须设置 `<Private>false</Private>`。
- 设置唯一的 `<PluginPackageName>`，它决定运行时插件目录名。
- 从分类项目目录导入 `..\..\..\build\PluginDeployment.targets`。
- 不增加插件之间的直接 `ProjectReference`。

新的 `plugin.json`：

```json
{
  "entryAssembly": "121MES.MyPlugin.dll"
}
```

加载器不会强制这三个名称完全相同：`plugin.json` 必须指向真实入口 DLL，
`PluginPackageName` 只决定部署目录名。但名称不一致会很难排查问题，建议保持：

```text
项目：121MES.MyPlugin
入口 DLL：121MES.MyPlugin.dll
PluginPackageName：MyPlugin
运行时目录：Plugins\MyPlugin
```

## 7. 如何实现 IPlugin

`IPlugin` 的当前定义位于 `121MES.Contracts/IPlugin.cs`。插件必须提供：

- `Id`：非空且全局唯一的标识，宿主按不区分大小写的方式检查重复。
- `Name`：显示在左侧插件菜单中的名称。
- `AutoStart`：是否由宿主在启动完成后自动启动。
- `StartAsync`：开始插件运行。
- `StopAsync`：停止插件并释放本次运行资源。

`Initialize(IPluginContext context)` 和 `CreateView()` 在接口中有默认实现，但需要
使用插件上下文或显示界面时应覆盖它们。

当前接口的核心签名如下：

```csharp
public interface IPlugin
{
    string Id { get; }

    string Name { get; }

    bool AutoStart { get; }

    void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
    }

    FrameworkElement? CreateView()
    {
        return null;
    }

    Task StartAsync(CancellationToken cancellationToken);

    Task StopAsync();
}
```

宿主通过 `Activator.CreateInstance(type)` 创建插件，因此插件应是公开、非抽象、
非泛型、可无参实例化的类。最简单的写法是保留一个隐式公开无参构造函数，不要给
插件类添加必须提供参数的构造函数。

当前示例把通用生命周期放在 `SamplePluginBase : IPlugin` 中，具体插件只需要提供
元数据：

```csharp
public sealed class ExamplePlugin : SamplePluginBase
{
    public override string Id => "sample.plugin";

    public override string Name => "示例插件";

    public override bool AutoStart => true;

    protected override string Description =>
        "这是第一个示例插件，界面通过 ViewModel 数据绑定显示。";
}
```

新建插件时，可以继续采用这一结构：

1. 复制 `SamplePluginBase` 的生命周期实现。
2. 将基类改成自己的名称，例如 `MyPluginBase`。
3. 新建 `MyPlugin : MyPluginBase`。
4. 只把 `Id`、`Name`、`AutoStart` 和插件说明改成新插件的值。
5. 如果不需要后台任务，可以删掉后台循环，`StartAsync` 和 `StopAsync` 直接
   返回 `Task.CompletedTask`。

`Id` 一经发布后不要随显示名称改变。配置覆盖、注册表、状态日志和测试都依赖它。

## 8. 如何实现插件 ViewModel

插件 ViewModel 放在插件项目的 `ViewModels` 目录中。当前示例的
`SamplePluginViewModel` 使用了以下四个要素：

1. 继承 `ObservableObject`。
2. 类声明为 `partial`。
3. 用 `[ObservableProperty]` 声明可变状态。
4. 用 `[RelayCommand]` 声明界面操作。

完整的状态和命令示例如下，代码直接取自当前的
`121.Plugins/99.Examples/Sample/ViewModels/SamplePluginViewModel.cs`：

```csharp
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mes121.SamplePlugin.ViewModels;

public sealed partial class SamplePluginViewModel : ObservableObject
{
    private readonly Dispatcher _dispatcher;
    private int _isRunning;
    private long _stateVersion;

    public SamplePluginViewModel(
        string title,
        string description,
        Dispatcher dispatcher)
    {
        Title = title;
        Description = description;
        _dispatcher = dispatcher
            ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public string Title { get; }

    public string Description { get; }

    [ObservableProperty]
    private string _status = "插件已加载，等待启动。";

    [ObservableProperty]
    private string _feedback = "点击按钮可验证命令和 MVVM 数据绑定。";

    [RelayCommand]
    private void PerformSampleAction()
    {
        Feedback = $"{Title}的按钮已通过 RelayCommand 调用 ViewModel。";
    }

    public void MarkRunning()
    {
        var stateVersion = Interlocked.Increment(ref _stateVersion);
        Interlocked.Exchange(ref _isRunning, 1);
        QueueStatusUpdate(
            "后台任务正在运行。",
            stateVersion,
            requireRunningState: true);
    }

    public void UpdateRuntime(TimeSpan elapsed)
    {
        if (Volatile.Read(ref _isRunning) == 0)
        {
            return;
        }

        QueueStatusUpdate(
            $"后台任务正在运行，已运行 {elapsed.TotalSeconds:F0} 秒。",
            Volatile.Read(ref _stateVersion),
            requireRunningState: true);
    }

    public void MarkStopped()
    {
        var stateVersion = Interlocked.Increment(ref _stateVersion);
        Interlocked.Exchange(ref _isRunning, 0);
        QueueStatusUpdate(
            "插件已停止。",
            stateVersion,
            requireRunningState: false);
    }

    private void QueueStatusUpdate(
        string status,
        long stateVersion,
        bool requireRunningState)
    {
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            return;
        }

        if (_dispatcher.CheckAccess())
        {
            ApplyStatus(status, stateVersion, requireRunningState);
            return;
        }

        try
        {
            _dispatcher.BeginInvoke(
                DispatcherPriority.DataBind,
                new Action(
                    () => ApplyStatus(
                        status,
                        stateVersion,
                        requireRunningState)));
        }
        catch (InvalidOperationException)
        {
            // 应用正在关闭时 Dispatcher 可能拒绝新的回调。
        }
    }

    private void ApplyStatus(
        string status,
        long stateVersion,
        bool requireRunningState)
    {
        if (stateVersion != Volatile.Read(ref _stateVersion))
        {
            return;
        }

        if (requireRunningState
            && Volatile.Read(ref _isRunning) == 0)
        {
            return;
        }

        Status = status;
    }
}
```

注意生成的名称：

- 字段 `_status` 生成属性 `Status`。
- 字段 `_feedback` 生成属性 `Feedback`。
- 方法 `PerformSampleAction` 生成命令 `PerformSampleActionCommand`。

字段名不能随意改成不符合工具包规则的名称，否则 XAML 中的绑定会找不到属性或命令。
如果 ViewModel 中只有只读值，可以直接使用普通 `get` 属性，不必添加
`[ObservableProperty]`。

`QueueStatusUpdate` 的规则：

- 已经在 UI 线程时直接赋值。
- 在后台线程时通过 `Dispatcher.BeginInvoke` 排队。
- Dispatcher 已关闭时不再投递更新。
- `_stateVersion` 防止旧的停止/运行回调覆盖快速重启后的新状态。
- 运行状态更新在执行时再次检查 `_isRunning`。

## 9. 如何实现插件 View

View 是插件自己的 WPF `UserControl`。当前示例 XAML 的关键部分为：

```xml
<UserControl x:Class="Mes121.SamplePlugin.Views.SamplePluginView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             Background="White">
    <Grid Margin="36">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto" />
            <RowDefinition Height="*" />
        </Grid.RowDefinitions>

        <StackPanel>
            <TextBlock FontSize="28"
                       FontWeight="SemiBold"
                       Foreground="#17324D"
                       Text="{Binding Title}" />
            <TextBlock Margin="0,8,0,0"
                       FontSize="14"
                       Foreground="#7A8DA0"
                       Text="{Binding Description}" />
        </StackPanel>

        <Border Grid.Row="1"
                Margin="0,24,0,0"
                Padding="28"
                VerticalAlignment="Top"
                Background="#F7FAFD"
                BorderBrush="#DDE5EF"
                BorderThickness="1"
                CornerRadius="10">
            <StackPanel>
                <TextBlock FontSize="16"
                           FontWeight="SemiBold"
                           Foreground="#17324D"
                           Text="插件运行状态" />
                <TextBlock Margin="0,10,0,0"
                           FontSize="14"
                           Foreground="#52677D"
                           Text="{Binding Status}"
                           TextWrapping="Wrap" />
                <TextBlock Margin="0,6,0,0"
                           FontSize="13"
                           Foreground="#7A8DA0"
                           Text="{Binding Feedback}"
                           TextWrapping="Wrap" />
                <Button Margin="0,18,0,0"
                        Padding="16,8"
                        HorizontalAlignment="Left"
                        Command="{Binding PerformSampleActionCommand}"
                        Content="执行示例操作" />
            </StackPanel>
        </Border>
    </Grid>
</UserControl>
```

code-behind 只保留构造和 `InitializeComponent()`：

```csharp
using System.Windows.Controls;

namespace Mes121.SamplePlugin.Views;

public partial class SamplePluginView : UserControl
{
    public SamplePluginView()
    {
        InitializeComponent();
    }
}
```

插件实现类负责创建 View 并设置 `DataContext`。当前示例在
`SamplePluginBase.CreateView()` 中这样做：

```csharp
public FrameworkElement CreateView()
{
    lock (_stateSyncRoot)
    {
        if (_view is null)
        {
            _view = new SamplePluginView();
            _viewModel ??= CreateViewModel(_view.Dispatcher);
            _view.DataContext = _viewModel;

            if (_hasStopped)
            {
                _viewModel.MarkStopped();
            }
            else if (_workerTask is { IsCompleted: false })
            {
                _viewModel.MarkRunning();
            }
        }

        return _view;
    }
}
```

ViewModel 的 Dispatcher 必须来自实际 View，也就是 `_view.Dispatcher`。不要在普通
后台线程中使用 `Dispatcher.CurrentDispatcher` 创建 ViewModel，否则会得到与该
后台线程绑定的 Dispatcher，而不是界面线程的 Dispatcher。

新建插件时必须同步修改：

- 文件名。
- XAML 根节点的 `x:Class`。
- code-behind 的命名空间和类名。
- `CreateView()` 中创建的 View 类型。
- View 绑定的属性名和命令名。

如果 `CreateView()` 返回 `null`，宿主会显示包含“未提供可显示的界面”的统一提示。
如果创建界面时抛出异常，宿主会记录日志并显示失败提示，不会中断其他插件。

## 10. 如何启动和停止插件

插件状态由宿主维护：

```text
Loaded -> Starting -> Running -> Stopping -> Stopped
                         |
                         +-> Faulted（启动或停止发生异常）
```

`Loaded`、`Stopped` 和 `Faulted` 状态都可以再次启动；启动或停止失败会进入
`Faulted`。

启动有两个入口：

1. `AutoStart == true` 的插件，在主窗口显示后由宿主自动调用 `StartAsync`。
2. `AutoStart == false` 的插件保持 `Loaded`，用户可以在主窗口点击“启动插件”
   按钮，或由宿主内部代码调用 `IPluginService.StartPluginAsync(pluginId)`。

主窗口顶部提供“启动插件”“停止插件”“移除界面”三个按钮，分别调用
`StartPluginAsync`、`StopPluginAsync` 和 `RemovePluginAsync`。插件处于启动中、
运行中或停止中时，“启动插件”按钮会被禁用，重复点击不会重复执行插件的
`StartAsync`；停止后的插件可以再次点击“启动插件”重新运行。

“移除界面”会停止并注销当前插件、移除缓存界面，但左侧菜单项仍然保留。再次选中
该菜单项时，宿主会重新注册插件并重新创建界面。移除状态会保存到
`Plugins.DisabledIds` 配置中，重启宿主后仍然有效，直到再次选中该插件。

宿主内部调用方式如下：

```csharp
await pluginService.StartPluginAsync("sample.plugin");
await pluginService.StopPluginAsync("sample.plugin");
```

插件实现 `StartAsync` 和 `StopAsync` 时必须遵守以下规则：

- 在 `StartAsync` 开头检查 `cancellationToken`。
- 把该令牌传给后台任务、通信循环或异步等待。
- `StartAsync` 启动后台工作后应尽快返回，不要一直等待后台循环结束。
- 重复启动不能创建两套后台任务。
- 宿主会在调用 `StopAsync` 前取消传给 `StartAsync` 的运行令牌。
- `StopAsync` 应取消并等待自己启动的后台任务结束。
- 重复停止应当安全。
- 不要让插件异常导致宿主或其他插件崩溃；宿主会记录插件启停异常并标记为
  `Faulted`。

宿主退出时默认使用 10 秒总等待预算，自动启动任务和插件停止任务共用这一预算。
插件不应在 `StartAsync` 或 `StopAsync` 中无限等待；预算耗尽后宿主会结束退出
等待，未完成的插件保持真实状态，不会被强制标记为 `Stopped`。

当前 `SamplePluginBase` 使用下面的方式创建与宿主运行令牌关联的后台任务：

```csharp
_workerCancellation =
    CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
_workerTask = RunBackgroundTaskAsync(_workerCancellation.Token);
_hasStopped = false;
_viewModel?.MarkRunning();
```

后台循环必须响应取消：

```csharp
try
{
    while (true)
    {
        await Task.Delay(StatusUpdateInterval, cancellationToken)
            .ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();
        var viewModel = Volatile.Read(ref _viewModel);
        viewModel?.UpdateRuntime(elapsed.Elapsed);
    }
}
catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
{
}
```

停止时取消任务并等待任务退出：

```csharp
viewModel?.MarkStopped();
workerCancellation.Cancel();

try
{
    await workerTask.ConfigureAwait(false);
}
finally
{
    // 清理任务和 CancellationTokenSource。
}
```

新建插件时建议保留 `SamplePluginBase` 中现成的生命周期锁、任务保存和资源清理代码，
只修改类名、日志文字和实际后台工作。不要为了让 `StartAsync` 保持“运行中”而等待
一个不会结束的循环。

统一线程更新规范：

- 后台任务只执行异步工作，不直接写 `[ObservableProperty]` 生成的属性。
- 后台任务使用 `Task.Delay(..., cancellationToken)`，不得使用 `Thread.Sleep`。
- 每次等待后检查取消令牌，再请求 ViewModel 更新。
- ViewModel 通过实际 View 的 Dispatcher 切回 UI 线程。
- 停止时先清除 ViewModel 的运行标记，再取消并等待后台任务结束。
- 不新增全局线程调度器；Dispatcher 由 View 的线程提供。

宿主还可以通过配置覆盖 `AutoStart` 默认值。配置键格式为：

```text
Plugins.AutoStart.<插件 Id>
```

例如：

```json
{
  "Plugins.AutoStart.sample.plugin": "false"
}
```

该文件位于程序目录下的 `Config/settings.json`。配置值必须是字符串形式的
`"true"` 或 `"false"`；无效值会记录错误并使用插件代码中的默认值。

## 11. 如何使用 PluginContext

`IPluginContext` 是宿主提供给插件的少量基础能力，当前包括：

- `LogInfo(string message)`：写入普通日志。
- `LogError(string message, Exception? exception = null)`：写入错误日志。
- `GetConfig(string key)`：读取字符串配置，不存在时返回 `null`。
- `SaveConfig(string key, string value)`：保存字符串配置。

宿主在插件注册前调用 `Initialize(IPluginContext context)`。如果插件需要上下文，
必须在自己的类中重新实现该方法并保存传给它的对象。当前
`ContextTestPlugin.Initialize` 的真实写法是：

```csharp
public void Initialize(IPluginContext context)
{
    ArgumentNullException.ThrowIfNull(context);

    context.LogInfo("ContextTestPlugin.Initialize");
    if (context.GetConfig("PluginContext.Exercise") != "true")
    {
        return;
    }

    context.SaveConfig("PluginContext.TestValue", "available");
    var value = context.GetConfig("PluginContext.TestValue");
    context.LogInfo($"ContextTestPlugin.Value={value}");
}
```

实际插件通常应把上下文保存到字段，供启停过程使用：

```csharp
private IPluginContext? _pluginContext;

public void Initialize(IPluginContext context)
{
    ArgumentNullException.ThrowIfNull(context);
    _pluginContext = context;
}
```

日志写入程序目录下的 `Logs/yyyy-MM-dd.log`。配置写入程序目录下的
`Config/settings.json`。

配置是宿主所有插件共用的一组键值，`IPluginContext` 不会自动给键名添加插件前缀。
因此插件必须自行使用稳定、明确的键名，例如：

```csharp
var value = _pluginContext?.GetConfig("MyPlugin.DeviceAddress");
_pluginContext?.SaveConfig("MyPlugin.DeviceAddress", "127.0.0.1");
```

不要依赖 `Mes121.App` 中的内部实现类型。插件只能使用
`121MES.Contracts` 暴露的公共接口。

## 12. 如何部署插件

插件项目导入了 `build/PluginDeployment.targets`。执行普通项目构建后，插件包会
自动复制到宿主统一部署目录：

```text
121MES.App/Plugins/<PluginPackageName>/
```

例如 Debug 构建的示例插件：

```text
121MES.App/Plugins/SamplePlugin/
├─ 121MES.SamplePlugin.dll
├─ 121MES.SamplePlugin.deps.json
├─ plugin.json
└─ CommunityToolkit.Mvvm.dll
```

`121MES.App` 构建时会把该目录复制到当前配置的运行输出：

```text
121MES.App/bin/<Configuration>/<TargetFramework>/Plugins/<PluginPackageName>/
```

Debug 和 Release 使用相同的插件包目录结构。共享部署目标会检查：

- 是否设置了 `PluginPackageName`。
- 是否生成了 `<项目名>.deps.json`。
- 项目目录中是否存在 `plugin.json`。

部署时需要注意：

- `Plugins` 根目录下不能直接放 DLL；每个插件必须有自己的直属子目录。
- 入口 DLL、`deps.json`、`plugin.json` 和插件私有依赖必须位于同一个插件目录。
- `121MES.Contracts.dll` 不进入插件包，由宿主提供。
- 不同插件目录不能使用相同的入口程序集名称。
- 插件 `Id` 必须全局唯一，大小写不同的重复 Id 也会被拒绝。
- 当前插件加载上下文不可回收；替换插件 DLL 后应退出并重新启动宿主。

手工部署时，也必须保持同样的目录结构。不要只复制入口 DLL，否则依赖文件缺失时
插件会在加载阶段失败。

当前解决方案中的 `tests/121MES.TestPlugins` 也会按同样规则部署到宿主 `Plugins`
目录，用于验证框架的加载、启停和异常隔离。调试宿主时在菜单中看到测试插件属于
正常现象，它们不是业务插件模板。

完成解决方案构建后，可以从仓库根目录启动宿主：

```powershell
dotnet run --project .\121MES.App\121MES.App.csproj
```

如果在 Visual Studio 中启动，将 `121MES.App` 设为启动项目，并构建整个解决方案，
确保插件项目先完成部署。

## 13. 如何运行测试

测试项目目标框架是 `net10.0-windows`，应在 Windows 上使用 .NET 10 SDK 执行。

在解决方案根目录运行全部测试：

```powershell
dotnet test .\121MES.Next.sln
```

先构建再运行已有测试产物：

```powershell
dotnet build .\121MES.Next.sln
dotnet test .\121MES.Next.sln --no-build
```

只运行示例插件测试：

```powershell
dotnet test .\tests\121MES.Tests\121MES.Tests.csproj --filter "FullyQualifiedName~SamplePluginTests"
```

只运行插件生命周期测试：

```powershell
dotnet test .\tests\121MES.Tests\121MES.Tests.csproj --filter "FullyQualifiedName~PluginManagerLifecycleTests"
```

只运行插件上下文测试：

```powershell
dotnet test .\tests\121MES.Tests\121MES.Tests.csproj --filter "FullyQualifiedName~PluginContextTests"
```

新增插件至少应手工验证以下内容：

- 宿主启动后菜单中出现正确的 `Name`。
- `plugin.json` 指向的 DLL 能正常加载。
- `CreateView()` 返回正确的 View，且 `DataContext` 是插件 ViewModel。
- XAML 能显示 ViewModel 数据，按钮命令可以执行。
- 后台状态更新都在 View 的 Dispatcher 线程执行。
- 停止后等待至少一个状态更新周期，界面不再变为运行状态。
- 连续重复启动只保留一个后台任务，快速启动和停止不产生异常。
- `AutoStart` 符合预期，停止后后台工作能够退出。
- 日志中能看到插件加载和启停记录，没有缺依赖或重复 Id。

如果要做自动化测试，可以参考现有测试：

- `tests/121MES.Tests/SamplePluginTests.cs`：元数据、View、Dispatcher 更新、重复启停和停止后无更新。
- `tests/121MES.Tests/PluginManagerLifecycleTests.cs`：插件加载、状态、自动启动和停止。
- `tests/121MES.Tests/PluginContextTests.cs`：上下文注入、日志和配置。
- `tests/121MES.Tests/PluginLoadSecurityTests.cs`：入口 DLL、依赖、重复项和异常隔离。
- `tests/121MES.Tests/PluginDiscoveryServiceTests.cs`：运行时与开发态插件目录解析。

## 新建插件验收清单

- 已复制并重命名 `121MES.SamplePlugin` 的项目、文件和类。
- 正式插件位于 `121.Plugins/<业务领域>/` 对应分类下。
- 新插件没有引用 `121MES.App`。
- 新插件没有直接引用其他插件项目或内部实现。
- `121MES.Contracts` 引用设置了 `<Private>false</Private>`。
- `UseWPF`、`EnableDynamicLoading`、`PluginPackageName` 已设置。
- `PluginDeployment.targets` 已导入。
- `plugin.json` 的 `entryAssembly` 是顶层 DLL 文件名。
- 插件 `Id` 全局唯一且不再随意改变。
- ViewModel 是 `partial`，属性和命令绑定名称正确。
- `CreateView()` 返回 View，用 View 的 Dispatcher 创建 ViewModel，并设置 `DataContext`。
- 后台线程只通过 Dispatcher 更新绑定属性，没有 `Thread.Sleep` 或 `async void` 业务循环。
- 重复启动不会创建重复任务，停止后不会继续更新界面。
- `StartAsync`、后台循环和 `StopAsync` 正确使用取消令牌并等待任务结束。
- 项目构建成功，插件包已出现在 `121MES.App/Plugins/...`。
- `dotnet test .\121MES.Next.sln` 通过。

## 参考代码

- [IPlugin.cs](121MES.Contracts/IPlugin.cs)
- [IPluginContext.cs](121MES.Contracts/IPluginContext.cs)
- [IPluginService.cs](121MES.App/Services/IPluginService.cs)
- [ExamplePlugin.cs](121.Plugins/99.Examples/Sample/ExamplePlugin.cs)
- [SamplePluginViewModel.cs](121.Plugins/99.Examples/Sample/ViewModels/SamplePluginViewModel.cs)
- [SamplePluginView.xaml](121.Plugins/99.Examples/Sample/Views/SamplePluginView.xaml)
- [SamplePluginView.xaml.cs](121.Plugins/99.Examples/Sample/Views/SamplePluginView.xaml.cs)
- [121MES.SamplePlugin.csproj](121.Plugins/99.Examples/Sample/121MES.SamplePlugin.csproj)
- [SamplePlugin/plugin.json](121.Plugins/99.Examples/Sample/plugin.json)
- [PluginDeployment.targets](build/PluginDeployment.targets)
- [HeadlessTestPlugin.cs](tests/121MES.TestPlugins/HeadlessTestPlugin.cs)
- [ContextTestPlugin.cs](tests/121MES.TestPlugins/ContextTestPlugin.cs)
- [PluginManager.cs](121MES.App/Services/Plugins/PluginManager.cs)
- [PluginLifecycleService.cs](121MES.App/Services/Plugins/PluginLifecycleService.cs)
- [SamplePluginTests.cs](tests/121MES.Tests/SamplePluginTests.cs)
- [PluginManagerLifecycleTests.cs](tests/121MES.Tests/PluginManagerLifecycleTests.cs)
