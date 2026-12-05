# 121MES.SocketPlugin

旧 MYSocket 设备服务端独立插件。

- 插件 Id：`device.socket`
- 包名：`SocketPlugin`
- 入口程序集：`121MES.SocketPlugin.dll`
- 部署目录：`121MES.App/Plugins/SocketPlugin/`

Socket 专用依赖位于 `ThirdParty/Socket/`。旧线格式使用不安全的
`BinaryFormatter`，仅应接入可信设备网络。
