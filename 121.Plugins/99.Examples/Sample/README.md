# 121MES 插件模板

`121MES.SamplePlugin` 是可复制使用的标准插件示例。
新插件不需要修改 Host 项目；编译后的插件包会自动部署到宿主的
`121MES.App/Plugins/<PluginPackageName>/` 目录，并由宿主在启动时发现。
本示例固定位于 `121.Plugins/99.Examples/Sample/`，属于结构示例而不是正式业务
插件；TestPlugins 固定在 `tests/121MES.TestPlugins/`，用于测试宿主框架。
正式业务插件应放在 `121.Plugins/<业务领域>/` 下。

## 应包含的文件

界面插件建议保留以下结构：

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

其中：

- `MyPlugin.cs` 包含 `IPlugin` 实现和插件生命周期。
- `ViewModels/` 保存插件独立 ViewModel。
- `Views/` 保存插件独立 WPF 界面。
- `plugin.json` 指定插件入口 DLL。
- 项目文件导入共享部署目标。

## 项目边界

插件项目只引用：

1. `121MES.Contracts`，并设置 `<Private>false</Private>`。
2. 插件自身确实使用的 NuGet 包。

不得引用 `121MES.App`、其他插件项目或对方的内部实现。Contracts 只承载宿主与
插件之间的公共契约，不承载业务实现；跨插件共享代码不能直接建立项目引用。

项目文件必须设置唯一的插件包目录，并导入共享部署目标：

```xml
<PropertyGroup>
  <RootNamespace>Mes121.MyPlugin</RootNamespace>
  <UseWPF>true</UseWPF>
  <EnableDynamicLoading>true</EnableDynamicLoading>
  <PluginPackageName>MyPlugin</PluginPackageName>
</PropertyGroup>

<ItemGroup>
  <ProjectReference Include="..\..\..\121MES.Contracts\121MES.Contracts.csproj">
    <Private>false</Private>
  </ProjectReference>
</ItemGroup>

<Import Project="..\..\..\build\PluginDeployment.targets" />
```

`PluginPackageName` 决定最终插件目录名，必须与入口 DLL 和
`plugin.json` 保持对应。

## 复制流程

1. 选择 `121.Plugins/` 下合适的业务领域目录。
2. 复制 `121.Plugins/99.Examples/Sample` 到 `121.Plugins/<业务领域>/121MES.MyPlugin/`，
   并删除复制结果中的 `bin`、`obj` 和 `.vs`。
3. 重命名项目文件、根命名空间、类名、XAML `x:Class` 和文件引用。
4. 将 `<PluginPackageName>` 改为新插件的目录名。
5. 将 `plugin.json` 的 `entryAssembly` 改为新入口 DLL 文件名。
6. 修改插件的 `Id` 和 `Name`。`Id` 必须全局唯一且长期稳定。
7. 根据插件实际需要调整 `CreateView`、`StartAsync` 和 `StopAsync`。
8. 将新项目加入 `.sln` 的 `121.Plugins` 和对应领域解决方案文件夹；
   Host 项目无需增加引用。
9. 编译新插件项目。

`plugin.json` 示例：

```json
{
  "entryAssembly": "121MES.MyPlugin.dll"
}
```

`entryAssembly` 必须是插件目录顶层的实际 DLL 文件名。

## 界面插件

界面插件保留 ViewModel、View 和 `CreateView()`，并在 `CreateView()` 中返回
插件独立视图，例如：

```csharp
public FrameworkElement CreateView()
{
    _view ??= new MyPluginView
    {
        DataContext = new MyPluginViewModel()
    };

    return _view;
}
```

不要在 Host 中硬编码插件类型、视图或菜单项。宿主只负责发现、加载和承载视图。

## 纯后台插件

纯后台插件不需要 ViewModel 或 View，也不需要实现 `CreateView()`。
`IPlugin.CreateView()` 的默认实现返回 `null`，宿主会显示统一的无界面提示页。

后台插件仍必须：

- 使用唯一的 `Id` 和明确的 `Name`。
- 在 `StartAsync` 中启动自己的后台任务。
- 使用传入的 `CancellationToken`。
- 在 `StopAsync` 中取消并等待后台任务结束。
- 不让一个插件的异常影响其他插件。

需要开机自动启动的常驻后台插件应返回 `AutoStart => true`。

## 编译和发现

编译插件项目后，共享部署目标会生成：

```text
121MES.App/Plugins/MyPlugin/
├─ 121MES.MyPlugin.dll
├─ 121MES.MyPlugin.deps.json
├─ plugin.json
└─ <插件私有运行时依赖>
```

`121MES.Contracts.dll` 不进入插件私有依赖，由宿主统一提供。

`121MES.App` 构建时会把统一部署目录复制到当前配置的运行输出。宿主扫描
`Plugins` 下的直属目录，并根据 `plugin.json` 的 `entryAssembly` 加载入口 DLL，
因此新插件不需要修改 Host 项目。

## 验收检查

- 插件 `Id` 全局唯一。
- `plugin.json`、入口 DLL 和 `PluginPackageName` 三者一致。
- 插件位于 `121.Plugins/<业务领域>/` 对应分类下。
- 项目未引用 `121MES.App`。
- 项目未直接引用其他插件项目或内部实现。
- Contracts 引用设置了 `Private=false`。
- 编译后 `Plugins/MyPlugin` 文件齐全。
- 宿主启动后能在菜单中看到新插件。
- 界面插件可显示 View；后台插件可独立启动和停止。
