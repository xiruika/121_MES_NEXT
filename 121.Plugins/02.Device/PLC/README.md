# 121MES.PlcPlugin

PLC 设备通讯独立插件。

- 插件 Id：`device.plc`
- 包名：`PlcPlugin`
- 入口程序集：`121MES.PlcPlugin.dll`
- 部署目录：`121MES.App/Plugins/PlcPlugin/`

PLC 专用第三方依赖位于 `ThirdParty/PLC/`，不会部署到 Socket 插件或测试项目。

## 目录结构

- `PlcPlugin.cs`：插件入口和生命周期管理。
- `Runtime/`：端口、连接、客户端和运行时装配。
- `Configuration/`：配置读取、结构校验和语义校验。
- `CommunicationUnits/`：通讯单元基类、配置、模型和具体业务单元。
- `Logging/`：插件上下文日志适配。
- `ThirdParty/PLC/`：PLC、TwinCAT 和原生依赖。

## 通讯单元

第一批：

- `ComUnit_HeartBeat`
- `ComUnit_AcqSignal`
- `ComUnit_ScanSignal`

第二批：

- `ComUnit_LimitVerify`
- `ComUnit_EquipState`
- `ComUnit_ReadMData`

第三批：

- `ComUnit_CompInstall`
- `ComUnit_ObtainProcPar`

第四批：

- `ComUnit_CodeReplace`
- `ComUnit_UnloadReport`
- `ComUnit_CompRemoval`

单元位于 `CommunicationUnits/`。`PlcRuntimeFactory` 根据每个配置的
`IsEnabled` 直接创建并注册通讯单元：

```csharp
manager.RegisterPort(options, client =>
{
    var units = new List<IPlcCommunicationUnit>();
    if (heartbeatOptions.IsEnabled)
    {
        units.Add(
            new ComUnit_HeartBeat(
                client,
                heartbeatOptions,
                timeProvider));
    }

    if (acqOptions.IsEnabled)
    {
        units.Add(new ComUnit_AcqSignal(client, acqOptions));
    }

    foreach (var scanOptions in scanOptionsCollection)
    {
        if (scanOptions.IsEnabled)
        {
            units.Add(
                new ComUnit_ScanSignal(
                    client,
                    scanOptions,
                    timeProvider));
        }
    }

    return units;
});
```

工厂参数就是该 `PlcConnectionService` 生命周期内唯一持有的客户端。通讯单元直接
保存 `PLC.AddrInfo`，因此旧地址对象中的 `LabelList`、地址类型和分段信息不会被
拆散。`ComUnit_HeartBeatOptions.IsEnabled=false` 时，运行工厂不会创建或注册
心跳单元，也不会为心跳建立独立 PLC 客户端或连接。

端口每轮先按注册顺序执行全部启用单元，再按 FIFO 顺序处理业务写回。PLC 断线时
本轮不执行通讯单元；禁用单元不执行 `Execute` 或 `Write`。普通 Stop/Disconnect
只断开客户端，最终插件释放时才 Dispose 客户端。

## 第二批职责边界

`ComUnit_LimitVerify` 仍属于 DevicePlugin，因为它负责 PLC 触发、账号读取、复位、
`"3"` 长度无效结果和权限/用户名/结果写回。账号有效时只发布
`VerifyRequested`，注销触发时发布 `LogoutRequested`。MES 刷卡登录、离线权限兜底
和本地账号合并由后续 `01.Access` 实现；Access 完成判定后通过所属端口的写队列
调用本单元的 `Write`。DevicePlugin 不保存或复制登录业务逻辑。

`ComUnit_EquipState` 周期读取整数状态，仅在变化时更新 `EquipState` 并发布
`EquipStateChanged`。设备状态上报由后续 `03.Integration` 消费，不在 PLC 单元内
直接调用 MES。

`ComUnit_ReadMData` 保留旧顺序：触发地址 → Int 数据 → String 数据 → 合并/转换 →
可选向触发地址写 `"2"`。合并顺序固定为“String 组在前、Int 组在后”，首项由
`MachineNoProvider`（未提供时使用 `MachineNo`）覆盖。转换器保留
`Coil/Battery/Exclude` 三类字段、`/100.0` 缩放到两位小数、OK/NG 和工位/原因码
映射。结果通过 `MDataReceived` 交给后续日志或业务消费者。

## 第三批语义

`ComUnit_CompInstall` 保留扫码、上机、下机、工装使用次数清零四条路径，共 13 个
旧地址槽。扫码和上机分支继续共用同一个 5000 ms 防呆时间；复位发生在防呆判断
之前。上机读取顺序固定为“触发地址 → 复位 `0` → 零部件条码”，条码不满足
`CodeLength` 时不发布事件。

上机成功应答按旧顺序写：

```text
Address_MaxQty
→ Address_AlertQty
→ Address_UsedQty
→ Address_Data
→ Address_InstallResult
→ Address_ComponentCode=""
```

`Address_InstallResult` 写原始结果码，`"1"` 和 `"2"` 不改写。旧实现中，前序写入
失败可能被后续写入结果覆盖、成功结果仍无条件尝试清空条码等返回/写入细节均保留。
下机数据通过 `UnloadSignalReceived` 发布 `DataType=1`，工装使用次数通过同一事件
发布 `DataType=2`。两个单元都不调用 MES。

`ComUnit_ObtainProcPar` 保留旧 7 项参数顺序和缩放规则，最终用英文逗号连接为
一个字符串，写一次 `Address_ObtainPar`。真实旧配置该地址包含 10 个
`*_MES_XiaFa[]` 标签，但旧调用方只产生 7 个值；迁移不擅自补齐或重排。旧现场
`Enable_ObtainParam=False`，功能门控仍由调用方负责。

## 第四批语义

`ComUnit_CodeReplace` 保留 9 个真实旧地址和多数组读取顺序：

```text
触发 → 电芯条码 → 电芯编码
→ 扫码时间 → 物料码 → 消耗量 → 完成标志 → NG 类型
```

物料消耗量逐元素按 `/100.0` 缩放；空物料码、空完成标志或无法解析的消耗量只丢弃
对应条目。读取完成后发布 `CodeReplaceReceived`，由后续业务决定临时 CSV 读取、
条码替换、正式文件写入、MES 出站和统计。T-01 关闭前，DevicePlugin 不实现这些
跨插件职责，也不保存 `MesParam` 替换队列。

`Addr_ReadFinish` 只写调用方提供的原始结果码，不转码。`IsReset=true` 时先向触发
地址写 `"0"`。

`ComUnit_UnloadReport` 和 `ComUnit_CompRemoval` 保留旧代码能力，但真实旧配置中
实例数为 0、没有任何现场地址。它们分别在下料/下机触发后发布 `DataType=0/1`
的设备事件，数量或状态保持原始字符串，不额外缩放；结果写入使用原始结果码。
模拟 PLC 测试只验证代码能力，不能作为现场运行验收。
