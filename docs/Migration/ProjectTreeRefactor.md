# 项目树与设备插件拆分

## 当前源码结构

```text
121MES.Next/
├─ 121MES.App/
├─ 121MES.Contracts/
├─ 121.Plugins/
│  ├─ 02.Device/
│  │  ├─ PLC/
│  │  └─ Socket/
│  └─ 99.Examples/
│     └─ Sample/
├─ tests/
│  ├─ 121MES.Tests/
│  └─ 121MES.TestPlugins/
├─ tools/
│  ├─ 121MES.ConfigImporter/
│  └─ 121MES.MYSocketProbe/
├─ build/
├─ docs/
└─ 121MES.Next.sln
```

## 迁移对照

| 迁移前 | 迁移后 |
|---|---|
| `121MES.SamplePlugin/` | `121.Plugins/99.Examples/Sample/` |
| `121MES.Tests/` | `tests/121MES.Tests/` |
| `121MES.TestPlugins/` | `tests/121MES.TestPlugins/` |
| `121.Plugins/02.Device/121MES.DevicePlugin/Plc/` | `121.Plugins/02.Device/PLC/Plc/` |
| `121.Plugins/02.Device/121MES.DevicePlugin/Socket/` | `121.Plugins/02.Device/Socket/Socket/` |
| `121.Plugins/02.Device/121MES.DevicePlugin/Logging/` | PLC 与 Socket 项目各自内部的 `Logging/` |
| `ThirdParty/PLC/` | `121.Plugins/02.Device/PLC/ThirdParty/PLC/` |
| `ThirdParty/Socket/` | `121.Plugins/02.Device/Socket/ThirdParty/Socket/` |

## 设备插件

| 插件 | Id | 包名 | 入口程序集 |
|---|---|---|---|
| PLC | `device.plc` | `PlcPlugin` | `121MES.PlcPlugin.dll` |
| Socket | `device.socket` | `SocketPlugin` | `121MES.SocketPlugin.dll` |

两个项目只引用 `121MES.Contracts` 和各自的第三方依赖，不互相引用。原聚合
`DevicePlugin` 入口已删除。

## 部署结果

构建后的插件包位于：

```text
121MES.App/Plugins/
├─ PlcPlugin/
│  ├─ 121MES.PlcPlugin.dll
│  ├─ 121MES.PlcPlugin.deps.json
│  ├─ PLC.dll
│  ├─ TwinCAT.Ads.dll
│  ├─ TcAdsDll.dll
│  └─ plugin.json
├─ SocketPlugin/
│  ├─ 121MES.SocketPlugin.dll
│  ├─ 121MES.SocketPlugin.deps.json
│  ├─ MYSocket.dll
│  ├─ System.Runtime.Serialization.Formatters.dll
│  └─ plugin.json
├─ SamplePlugin/
└─ TestPlugins/
```

`121.Plugins/02.Device/PLC` 和 `Socket` 等源码分类目录不会复制到运行时
`Plugins` 目录。
