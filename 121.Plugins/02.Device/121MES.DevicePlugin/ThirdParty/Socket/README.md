# Legacy MYSocket Dependency

The file is copied unchanged from:

`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922\MESAPP\Resources\Import\MYSocket.dll`

| File | Version | Size | SHA-256 |
|---|---:|---:|---|
| `MYSocket.dll` | 1.0.24.1016 | 13,312 | `2D62CC53797F7A226058C5CF56C29BC8B5129045285ED779A73AB11BA5D33B55` |

The legacy wire format uses `BinaryFormatter` without a length frame.

On .NET 10 the old DLL cannot serialize or deserialize by default. The DevicePlugin
therefore references `System.Runtime.Serialization.Formatters 10.0.14` and sets
`System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization` before
starting the legacy server.

This compatibility switch permits unsafe deserialization of network data. The
server must only be exposed to explicitly trusted device clients and networks.
