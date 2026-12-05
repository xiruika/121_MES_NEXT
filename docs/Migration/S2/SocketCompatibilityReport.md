# MYSocket.dll .NET 10 兼容性报告

## 结论

`MYSocket.dll 1.0.24.1016` 可以在 .NET 10 进程中加载，但旧的发送和接收实现依赖
`BinaryFormatter`。NET 10 默认禁止该 API，因此不能直接工作。

仓库中的 DevicePlugin 采用以下兼容路径：

1. 引用 `System.Runtime.Serialization.Formatters 10.0.14`。
2. 在启动旧 `SocketServer` 前显式设置
   `System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization=true`。
3. 继续使用旧 `MYSocket.SocketServer` 和原 BinaryFormatter 线格式。

该开关允许对网络数据执行不安全的二进制反序列化，只能用于明确可信的设备网络。

## 制品身份

| 项目 | 值 |
|---|---|
| 文件 | `MYSocket.dll` |
| 版本 | `1.0.24.1016` |
| 大小 | 13,312 字节 |
| SHA-256 | `2D62CC53797F7A226058C5CF56C29BC8B5129045285ED779A73AB11BA5D33B55` |
| 运行时引用 | `mscorlib 4.0.0.0`、`System 4.0.0.0` |

## .NET 10 运行结果

使用 `tools/121MES.MYSocketProbe`，在 `10.0.14` 运行时进行纯内存序列化测试：

- 默认配置：
  `NotSupportedException: BinaryFormatter serialization and deserialization are disabled within this application.`
- 引用兼容包并显式启用开关：
  序列化成功，`SocketTransferDataKit` 往返后 `DeviceID` 保持一致。

## 旧服务端 API

- `SocketServer(string netIP = "127.0.0.1", int netPort = 8080, int maxNum = 10)`
- `eventReceiveData(SocketTransferDataKit)`
- `SocketMsgCallBackEvent(SocketMsgCallBackEventArgs)`
- `StartServer()`
- `Send(SocketTransferDataKit)`
- `Close()`

## 必须保留的旧行为

- TCP 数据体直接使用 `BinaryFormatter`，没有长度前缀。
- 接收端固定读取 `Socket.Receive(byte[])`，然后把整个接收缓冲区交给
  `BinaryFormatter.Deserialize`。
- `Send` 向所有在线客户端广播同一数据包。
- 单个客户端由独立后台线程接收。

这些行为意味着 TCP 分片、合包、超过旧读取缓冲区或非旧协议数据都可能导致反序列化失败，
客户端随后会被旧 DLL 关闭。本任务未替换线格式。

## 旧 DLL 关闭缺陷

静态 IL 检查显示，`SocketServer.Close()` 先对监听 Socket 调用 `Shutdown`。若该调用异常，
外层 `catch` 会跳过后续 `Close/Dispose`，导致监听端口继续占用。

新封装在调用旧 `Close()` 后，通过固定版本字段执行兜底关闭：

- 关闭全部 `SocketClient` Socket。
- 关闭并释放旧 `SocketServer.Server` 监听 Socket。
- 清空监听字段，使旧监听线程在下一次循环退出。

该兜底只修复资源释放，不改变消息格式或设备指令。

## 客户端状态通知

旧 DLL 没有公开连接/断开事件。新封装轮询固定版本 `SocketServer.ClientArr` 中每个
`SocketClient.isUse` 字段，并在状态变化时发布通知。此实现依赖已验证的 DLL 版本，
替换 DLL 时必须重新验证私有字段布局。

## 验证边界

- 已完成：回环模拟客户端连接、收发、断开、端口占用、连续启停 10 次、回调异常隔离。
- 未完成：真实设备客户端、目标现场网卡、防火墙、长连接和真实分片网络验证。
