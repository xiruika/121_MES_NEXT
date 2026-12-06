# 121MES.SocketPlugin

旧 MYSocket 设备服务端独立插件。

- 插件 Id：`device.socket`
- 包名：`SocketPlugin`
- 入口程序集：`121MES.SocketPlugin.dll`
- 部署目录：`121MES.App/Plugins/SocketPlugin/`

Socket 专用依赖位于 `ThirdParty/Socket/`。旧线格式使用不安全的
`BinaryFormatter`，仅应接入可信设备网络。

## 目录结构

- `SocketPlugin.cs`：插件入口和生命周期管理。
- `Runtime/`：Socket 服务、客户端监控、选项和事件模型。
- `Legacy/`：旧 MYSocket 适配、旧配置读取和 BinaryFormatter 兼容许可。
- `Logging/`：插件上下文日志适配。
- `ThirdParty/Socket/`：`MYSocket.dll`。
