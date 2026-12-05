# Legacy PLC Dependencies

These files are copied unchanged from the validated legacy application:

`C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922`

| File | Version | Size | SHA-256 |
|---|---:|---:|---|
| `PLC.dll` | 1.0.23.1211 | 69,120 | `1F8F4F2B7E065276B881FF5FE87377D6EAEF2259F9AB594FA176C1A6D48C6154` |
| `TwinCAT.Ads.dll` | 2.0.10.0 | 139,264 | `48F7C256656A0E05300BFF97A8BC7714F32D332CDFC3E696A61603C98342A85C` |
| `TcAdsDll.dll` | 2.11.0.41 | 627,200 | `39B38AC175B0127D7A3F75602A169365967F461022A32B336E5B9AE0F68B72D5` |

`TcAdsDll.dll` is x64 and the host must remain an x64 process.

The compatibility report proves loading and safe object creation only. It does
not constitute validation against a real PLC, AMS Router, or production network.
