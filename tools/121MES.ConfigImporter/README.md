# 121MES 旧配置导入工具

将旧 MES `SysConfig` 按 S0 白名单转换为新 `settings.json`。工具只读旧配置，
并在输出目录的 `Migration` 子目录保存源文件备份、哈希清单和转换报告。

## 使用

```powershell
dotnet run --project tools/121MES.ConfigImporter -- `
  --legacy-config 'C:\Users\C1671ZYK\Desktop\MESAPP_CY121 20260922\MESAPP\bin\Debug\SysConfig' `
  --output 'artifacts\S1-03\Config'
```

目标已有 `settings.json` 时，必须显式添加 `--overwrite`。工具会先备份上一版
新配置，再执行原子替换。

## 输出

- `settings.json`：新配置。
- `Migration/<run>/source-backup/`：五类非账号配置的原始备份。
- `Migration/<run>/previous-new-config/settings.json`：使用 `--overwrite` 时的上一版新配置。
- `Migration/<run>/conversion-report.json`：完整机器可读转换报告。
- `Migration/<run>/conversion-report.md`：转换摘要。

## UserInfo.ini

普通配置迁移只读取账号角色是否存在，不解密或导出密码。账号角色保持“待确认”，
原 `UserInfo.ini` 原位保留并记录 SHA-256，不复制到普通备份目录。

## 退出码

- `0`：转换、逐字段回读和旧文件完整性校验均通过。
- `1`：转换或校验失败。
- `2`：命令行参数错误。
