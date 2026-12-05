# 121MES.PlcPlugin

PLC 设备通讯独立插件。

- 插件 Id：`device.plc`
- 包名：`PlcPlugin`
- 入口程序集：`121MES.PlcPlugin.dll`
- 部署目录：`121MES.App/Plugins/PlcPlugin/`

PLC 专用第三方依赖位于 `ThirdParty/PLC/`，不会部署到 Socket 插件或测试项目。

## 第一批通讯单元

- `ComUnit_HeartBeat`
- `ComUnit_AcqSignal`
- `ComUnit_ScanSignal`

三个单元位于 `Plc/CommunicationUnits/`，通过 `PlcPort.ReplaceCommunicationUnits`
或 `PlcPortManager.RegisterPort` 按旧配置列表顺序注册。通讯单元直接保存
`PLC.AddrInfo`，因此旧地址对象中的 `LabelList`、地址类型和分段信息不会被拆散。

端口每轮先按注册顺序执行全部启用单元，再按 FIFO 顺序处理业务写回。PLC 断线时
本轮不执行通讯单元；禁用单元不执行 `Execute` 或 `Write`。
