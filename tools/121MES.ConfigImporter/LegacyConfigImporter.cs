using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Mes121.App.Services;
using Mes121.Contracts.Logging;

namespace Mes121.ConfigImporter;

/// <summary>
/// 描述一次旧 MES 配置读取或导入结果。
/// </summary>
internal sealed class LegacyConfigImportResult
{
    internal bool Succeeded { get; set; }

    internal int ImportedCount { get; set; }

    internal int SkippedCount { get; set; }

    internal List<string> Errors { get; } = new();

    internal List<string> Warnings { get; } = new();

    internal List<LegacyConfigFieldReference> IgnoredFields { get; } = new();

    internal List<LegacyConfigFieldReference> DefaultFields { get; } = new();

    internal List<LegacyConfigFieldReference> PendingFields { get; } = new();

    internal Dictionary<string, string> Values { get; } =
        new(StringComparer.Ordinal);
}

internal sealed record LegacyConfigFieldReference(
    string SourceFile,
    string Field,
    string Reason);

/// <summary>
/// 只读解析旧 MES 配置，并按显式白名单生成新配置键值。
/// </summary>
internal static class LegacyConfigImporter
{
    private static readonly string[] SysParamFields =
    {
        "SaveRootPath",
        "IsSaveData",
        "IsSaveLog",
        "CycleTime",
        "Enable_CycleLog",
        "MachineNo",
        "DayShift",
        "NightShift",
        "Enable_ObtainParam",
        "IsDelTempBatteryData",
        "Enable_AppendPrefixForDateFolder"
    };

    private static readonly string[] MesEndpointFields =
    {
        "UserLoginVerifyIAddr",
        "ObtainProcessingInfoIAddr",
        "MachStatusReportIAddr",
        "MachAlarmReportIAddr",
        "FeedingReportIAddr",
        "UnloadReportIAddr",
        "MachProcParamCollectIAddr",
        "ComponentInstallationIAddr",
        "ComponentRemovalIAddr",
        "ToolingUsageIAddr",
        "InboundCheckAndDataIAddr",
        "OutboundCheckAndDataIAddr"
    };

    private static readonly string[] MesIdentityFields =
    {
        "FactoryNo",
        "LineName",
        "MachineNo",
        "WorkShopSection"
    };

    private static readonly string[] PlcProductionSections =
    {
        "PLCInfo_Com_Signal",
        "PLCInfo_Com_Mes"
    };

    private static readonly string[] PlcFields =
    {
        "PlcType",
        "RemoteIP",
        "RemotePort",
        "LocalIP",
        "LocalPort",
        "IsBindLocal",
        "PingNum",
        "PingTimeOut"
    };

    private static readonly string[] UserInfoRoles =
    {
        "E_Developer",
        "E_Administrator",
        "E_Engineer",
        "E_Operator"
    };

    private static readonly HashSet<string> MappedMesParamFields = new(
        MesEndpointFields
            .Concat(MesIdentityFields)
            .Concat(new[]
            {
                "OfflineDataUploadFlag",
                "UploadToolUsageTimeSpan",
                "UploadStateTimeSpan",
                "ProductionMode",
                "StartIP",
                "EndIP",
                "IntranetInfoDataList",
                "ShareFolderName",
                "BatteryNGTypeList"
            }),
        StringComparer.Ordinal);

    private static readonly HashSet<string> KnownSkippedMesParamFields = new(
        new[]
        {
            "OnlineState",
            "MesServerAddr",
            "MqAddress",
            "MqPort",
            "MqUserID",
            "MqPassword",
            "ExchangeName",
            "MqQueueName",
            "OperateName",
            "OprSequenceNo",
            "WipOrderNo",
            "WipOrderNoList",
            "NGFolderName",
            "UploadNGPictruePath",
            "UploadNGPictrue",
            "EquipState",
            "CodeReplaceLock",
            "CodeReplaceDataList",
            "Mysqlinfo",
            "MysqlRootPath",
            "MysqlPath",
            "MysqldumpPath",
            "Enable_MysqlBackup",
            "MysqlBackupPath",
            "MysqlBackupName",
            "LastBackupTime"
        },
        StringComparer.Ordinal);

    internal static LegacyConfigImportResult Read(
        string legacyConfigDirectory)
    {
        var result = new LegacyConfigImportResult();

        if (!Directory.Exists(legacyConfigDirectory))
        {
            result.Errors.Add(
                $"旧配置目录不存在：{legacyConfigDirectory}");
            return result;
        }

        ReadSysParam(legacyConfigDirectory, result);
        ReadMesParam(legacyConfigDirectory, result);
        ReadObtainProcessParData(legacyConfigDirectory, result);
        ReadServerNet(legacyConfigDirectory, result);
        ReadPlcCom(legacyConfigDirectory, result);
        ReadUserInfoMetadata(legacyConfigDirectory, result);

        result.Succeeded = result.Errors.Count == 0;

        if (result.Succeeded && result.Values.Count == 0)
        {
            result.Warnings.Add(
                "旧配置目录中没有可导入的配置字段，将使用新配置默认值。");
        }

        return result;
    }

    /// <summary>
    /// 读取旧 MES 配置，并按显式白名单原子合并到新配置。
    /// </summary>
    internal static LegacyConfigImportResult Import(
        string legacyConfigDirectory,
        ConfigService configService,
        ILogService logService,
        bool overwriteExisting = false)
    {
        ArgumentNullException.ThrowIfNull(configService);
        ArgumentNullException.ThrowIfNull(logService);

        if (configService.ConfigDirectory.Length == 0)
        {
            var invalidConfigResult = new LegacyConfigImportResult();
            AddImportError(
                invalidConfigResult,
                "导入旧配置失败：新配置目录无效。");
            LogImportErrors(logService, invalidConfigResult);
            return invalidConfigResult;
        }

        if (string.IsNullOrWhiteSpace(legacyConfigDirectory))
        {
            var missingPathResult = new LegacyConfigImportResult();
            AddImportError(
                missingPathResult,
                "导入旧配置失败：旧配置目录不能为空。");
            LogImportErrors(logService, missingPathResult);
            return missingPathResult;
        }

        string resolvedLegacyDirectory;
        try
        {
            resolvedLegacyDirectory = Path.GetFullPath(
                legacyConfigDirectory);
        }
        catch (Exception exception)
        {
            var invalidPathResult = new LegacyConfigImportResult();
            AddImportError(
                invalidPathResult,
                $"导入旧配置失败：旧配置目录“{legacyConfigDirectory}”无效。{exception.Message}");
            LogImportErrors(logService, invalidPathResult);
            return invalidPathResult;
        }

        var result = Read(resolvedLegacyDirectory);
        if (!result.Succeeded)
        {
            LogImportErrors(logService, result);
            return result;
        }

        if (!configService.SaveStrings(
                result.Values,
                overwriteExisting,
                out var importedCount,
                out var skippedCount))
        {
            AddImportError(
                result,
                $"导入旧配置失败：无法原子保存“{configService.ConfigFilePath}”。");
            LogImportErrors(logService, result);
            return result;
        }

        result.ImportedCount = importedCount;
        result.SkippedCount += skippedCount;
        result.Succeeded = true;

        logService.Info(
            $"旧配置导入完成：已写入 {importedCount} 项，"
            + $"跳过 {result.SkippedCount} 项，"
            + $"警告 {result.Warnings.Count} 条。");

        return result;
    }

    private static void LogImportErrors(
        ILogService logService,
        LegacyConfigImportResult result)
    {
        foreach (var error in result.Errors)
        {
            logService.Error(error);
        }
    }

    private static void AddImportError(
        LegacyConfigImportResult result,
        string message)
    {
        result.Succeeded = false;
        result.Errors.Add(message);
    }

    private static void ReadSysParam(
        string legacyConfigDirectory,
        LegacyConfigImportResult result)
    {
        var filePath = Path.Combine(
            legacyConfigDirectory,
            "SysParam",
            "SysParam.ini");
        var ini = TryReadIni(filePath, result, required: false);
        if (ini is null)
        {
            return;
        }

        var section = ini.GetSection("SysParam");
        if (section is null)
        {
            result.Errors.Add(
                $"{filePath}: 缺少 [SysParam] 节。");
            return;
        }

        foreach (var field in SysParamFields)
        {
            if (!TryGetIniValue(section, field, filePath, result, out var source))
            {
                continue;
            }

            if (!TryNormalizeSysParamValue(
                    field,
                    source.Value,
                    filePath,
                    source.LineNumber,
                    result,
                    out var normalizedValue))
            {
                continue;
            }

            result.Values[$"PublicVar.{field}"] = normalizedValue;
        }

        AddUnknownIniWarnings(
            section,
            SysParamFields,
            filePath,
            result);
    }

    private static void ReadMesParam(
        string legacyConfigDirectory,
        LegacyConfigImportResult result)
    {
        var filePath = Path.Combine(
            legacyConfigDirectory,
            "MesParam",
            "MesParam.xml");
        if (!File.Exists(filePath))
        {
            result.Warnings.Add(
                $"旧配置文件不存在，已使用默认值：{filePath}");
            return;
        }

        var document = TryLoadXml(filePath, result);
        if (document?.Root is null)
        {
            return;
        }

        if (!NameEquals(document.Root, "MesParam"))
        {
            result.Errors.Add(
                $"{filePath}: XML 根元素必须是 MesParam，实际为 {document.Root.Name.LocalName}。");
            return;
        }

        var elements = document.Root.Elements().ToList();
        var duplicate = elements
            .GroupBy(element => element.Name.LocalName, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            result.Errors.Add(
                $"{filePath}: XML 字段“{duplicate.Key}”重复出现。");
            return;
        }

        var elementsByField = elements.ToDictionary(
            element => element.Name.LocalName,
            StringComparer.Ordinal);
        var values = elementsByField.ToDictionary(
            item => item.Key,
            item => item.Value.Value,
            StringComparer.Ordinal);

        foreach (var field in MesEndpointFields)
        {
            if (!TryGetXmlValue(values, field, filePath, result, out var source))
            {
                continue;
            }

            if (!Uri.TryCreate(source.Trim(), UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp
                    && uri.Scheme != Uri.UriSchemeHttps))
            {
                result.Errors.Add(
                    $"{filePath}: MesParam.{field} 不是有效的 HTTP/HTTPS 地址。");
                continue;
            }

            result.Values[$"MesParam.{field}"] = source.Trim();
        }

        foreach (var field in MesIdentityFields)
        {
            if (!TryGetXmlValue(values, field, filePath, result, out var source))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(source))
            {
                result.Errors.Add(
                    $"{filePath}: MesParam.{field} 不能为空。");
                continue;
            }

            result.Values[$"MesParam.{field}"] = source.Trim();
        }

        MapBoolean(
            values,
            "OfflineDataUploadFlag",
            filePath,
            result);
        MapPositiveDouble(
            values,
            "UploadToolUsageTimeSpan",
            filePath,
            result);
        MapPositiveDouble(
            values,
            "UploadStateTimeSpan",
            filePath,
            result);
        MapProductionMode(values, filePath, result);
        MapIpAddress(values, "StartIP", filePath, result);
        MapIpAddress(values, "EndIP", filePath, result);
        MapIntranetInfoDataList(elementsByField, filePath, result);
        MapBatteryNgTypes(elementsByField, filePath, result);

        if (TryGetXmlValue(
                values,
                "ShareFolderName",
                filePath,
                result,
                out var shareFolderName))
        {
            if (string.IsNullOrWhiteSpace(shareFolderName))
            {
                result.Errors.Add(
                    $"{filePath}: MesParam.ShareFolderName 不能为空。");
            }
            else
            {
                result.Values["MesParam.ShareFolderName"] =
                    shareFolderName.Trim();
            }
        }

        var runtimeFieldCount = 0;
        foreach (var element in elements)
        {
            var field = element.Name.LocalName;
            if (MappedMesParamFields.Contains(field))
            {
                continue;
            }

            if (KnownSkippedMesParamFields.Contains(field)
                || IsRuntimeMaterialField(field))
            {
                result.IgnoredFields.Add(new LegacyConfigFieldReference(
                    filePath,
                    field,
                    KnownSkippedMesParamFields.Contains(field)
                        ? "运行时、废弃或敏感字段，未导入。"
                        : "运行时物料/工装条码状态，未导入。"));
                runtimeFieldCount++;
                continue;
            }

            result.Warnings.Add(
                $"{filePath}: 未识别的 MesParam 字段“{field}”已跳过。");
            result.IgnoredFields.Add(new LegacyConfigFieldReference(
                filePath,
                field,
                "未识别的字段，未导入。"));
            result.SkippedCount++;
        }

        if (runtimeFieldCount > 0)
        {
            result.SkippedCount += runtimeFieldCount;
            result.Warnings.Add(
                $"{filePath}: 已跳过 {runtimeFieldCount} 个运行时、废弃或敏感字段，不写入新配置。");
        }
    }

    private static void ReadObtainProcessParData(
        string legacyConfigDirectory,
        LegacyConfigImportResult result)
    {
        var filePath = Path.Combine(
            legacyConfigDirectory,
            "MesParam",
            "ObtainProcessParData.ini");
        var ini = TryReadIni(filePath, result, required: false);
        if (ini is null)
        {
            return;
        }

        var section = ini.GetSection("ObtainProcessParData");
        if (section is null)
        {
            result.Errors.Add(
                $"{filePath}: 缺少 [ObtainProcessParData] 节。");
            return;
        }

        foreach (var item in section.Values)
        {
            if (!IsValidConfigurationKey(item.Key))
            {
                result.Errors.Add(
                    $"{filePath}({item.Value.LineNumber}): 非法配置键“{item.Key}”。");
                continue;
            }

            if (item.Key.Equals(
                    "DataReadFlag",
                    StringComparison.OrdinalIgnoreCase))
            {
                if (!TryNormalizeBoolean(item.Value.Value, out var booleanValue))
                {
                    result.Errors.Add(
                        $"{filePath}({item.Value.LineNumber}): {item.Key} 必须是布尔值。");
                    continue;
                }

                result.Values["ObtainProcessParData.DataReadFlag"] =
                    booleanValue;
                continue;
            }

            if (!decimal.TryParse(
                    item.Value.Value,
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture,
                    out _))
            {
                result.Errors.Add(
                    $"{filePath}({item.Value.LineNumber}): {item.Key} 必须是数值。");
                continue;
            }

            result.Values[$"ObtainProcessParData.{item.Key}"] =
                item.Value.Value;
        }
    }

    private static void ReadServerNet(
        string legacyConfigDirectory,
        LegacyConfigImportResult result)
    {
        var filePath = Path.Combine(
            legacyConfigDirectory,
            "ServerNet.xml");
        if (!File.Exists(filePath))
        {
            result.Warnings.Add(
                $"旧配置文件不存在，已使用默认值：{filePath}");
            return;
        }

        var document = TryLoadXml(filePath, result);
        if (document?.Root is null)
        {
            return;
        }

        if (!NameEquals(document.Root, "NetInfo"))
        {
            result.Errors.Add(
                $"{filePath}: XML 根元素必须是 NetInfo，实际为 {document.Root.Name.LocalName}。");
            return;
        }

        var netIp = GetChildValue(document.Root, "NetIP");
        if (!IPAddress.TryParse(netIp, out _))
        {
            result.Errors.Add(
                $"{filePath}: ServerNet.NetIP 不是有效 IP 地址。");
        }
        else
        {
            result.Values["ServerNet.NetIP"] = netIp!.Trim();
        }

        var netPortValue = GetChildValue(document.Root, "NetPort");
        if (!int.TryParse(
                netPortValue,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var netPort)
            || netPort is < 1 or > 65535)
        {
            result.Errors.Add(
                $"{filePath}: ServerNet.NetPort 必须是 1 到 65535 之间的整数。");
        }
        else
        {
            result.Values["ServerNet.NetPort"] =
                netPort.ToString(CultureInfo.InvariantCulture);
        }

        result.Warnings.Add(
            $"{filePath}: 已按兼容字段保存；Socket 通信底座已实现，"
            + "具体监听端口由运行时启动配置控制。");
    }

    private static void ReadPlcCom(
        string legacyConfigDirectory,
        LegacyConfigImportResult result)
    {
        var filePath = Path.Combine(
            legacyConfigDirectory,
            "PLC",
            "PLCCom.ini");
        var ini = TryReadIni(filePath, result, required: false);
        if (ini is null)
        {
            return;
        }

        var productionSectionCount = 0;
        foreach (var sectionName in PlcProductionSections)
        {
            var section = ini.GetSection(sectionName);
            if (section is null)
            {
                result.Warnings.Add(
                    $"{filePath}: 缺少正式 PLC 配置节 [{sectionName}]。");
                continue;
            }

            productionSectionCount++;
            foreach (var field in PlcFields)
            {
                if (!TryGetIniValue(
                        section,
                        field,
                        filePath,
                        result,
                        out var source))
                {
                    continue;
                }

                if (!TryNormalizePlcValue(
                        field,
                        source.Value,
                        filePath,
                        source.LineNumber,
                        result,
                        out var normalizedValue))
                {
                    continue;
                }

                result.Values[$"PLCCom.{sectionName}.{field}"] =
                    normalizedValue;
            }

            AddUnknownIniWarnings(
                section,
                PlcFields,
                filePath,
                result);
        }

        if (productionSectionCount == 0)
        {
            result.Errors.Add(
                $"{filePath}: 未找到任何正式 PLC 配置节。");
        }

        foreach (var sectionName in ini.Sections.Keys)
        {
            if (PlcProductionSections.Contains(
                    sectionName,
                    StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Warnings.Add(
                $"{filePath}: 未启用的 PLC 配置节 [{sectionName}] 未导入。");
            result.IgnoredFields.Add(new LegacyConfigFieldReference(
                filePath,
                sectionName,
                "非正式 PLC 端口，未导入。"));
            result.SkippedCount++;
        }
    }

    private static void ReadUserInfoMetadata(
        string legacyConfigDirectory,
        LegacyConfigImportResult result)
    {
        var parentDirectory = Path.GetDirectoryName(legacyConfigDirectory);
        if (string.IsNullOrWhiteSpace(parentDirectory))
        {
            result.PendingFields.Add(new LegacyConfigFieldReference(
                "UserInfo.ini",
                "账号信息",
                "无法确定 UserInfo.ini 位置，等待账号专项迁移确认。"));
            return;
        }

        var filePath = Path.Combine(parentDirectory, "UserInfo.ini");
        if (!File.Exists(filePath))
        {
            result.PendingFields.Add(new LegacyConfigFieldReference(
                filePath,
                "账号信息",
                "旧账号文件不存在，未迁移。"));
            return;
        }

        IniDocument ini;
        try
        {
            ini = ParseIni(ReadTextFile(filePath), filePath, result);
        }
        catch (Exception exception)
        {
            result.Warnings.Add(
                $"{filePath}: 账号文件元数据读取失败，未读取或迁移密码：{exception.Message}");
            result.PendingFields.Add(new LegacyConfigFieldReference(
                filePath,
                "账号信息",
                "账号文件元数据无法解析，等待账号专项迁移。"));
            return;
        }

        var section = ini.GetSection("UserInfo");
        if (section is null)
        {
            result.Warnings.Add(
                $"{filePath}: 缺少 [UserInfo] 节，账号信息未迁移。");
            result.PendingFields.Add(new LegacyConfigFieldReference(
                filePath,
                "账号信息",
                "缺少 UserInfo 节，等待账号专项迁移。"));
            return;
        }

        var detectedRoleCount = 0;
        foreach (var role in UserInfoRoles)
        {
            if (!section.Values.ContainsKey(role))
            {
                continue;
            }

            detectedRoleCount++;
            result.PendingFields.Add(new LegacyConfigFieldReference(
                filePath,
                role,
                "账号密码使用旧 DES 且未获专项迁移确认，未读取明文、未写入新配置。"));
        }

        result.Warnings.Add(
            $"{filePath}: 检测到 {detectedRoleCount} 个本地账号角色，"
            + "均保持待确认，普通配置迁移未复制账号或密码。");
    }

    private static bool TryNormalizeSysParamValue(
        string field,
        string value,
        string filePath,
        int lineNumber,
        LegacyConfigImportResult result,
        out string normalizedValue)
    {
        normalizedValue = string.Empty;

        if (field is "IsSaveData"
            or "IsSaveLog"
            or "Enable_CycleLog"
            or "Enable_ObtainParam"
            or "IsDelTempBatteryData"
            or "Enable_AppendPrefixForDateFolder")
        {
            if (!TryNormalizeBoolean(value, out normalizedValue))
            {
                result.Errors.Add(
                    $"{filePath}({lineNumber}): {field} 必须是布尔值。");
                return false;
            }

            return true;
        }

        if (field == "CycleTime")
        {
            if (!int.TryParse(
                    value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var cycleTime)
                || cycleTime <= 0)
            {
                result.Errors.Add(
                    $"{filePath}({lineNumber}): CycleTime 必须是正整数。");
                return false;
            }

            normalizedValue = cycleTime.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        if (field is "DayShift" or "NightShift")
        {
            if (!TimeSpan.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    out _))
            {
                result.Errors.Add(
                    $"{filePath}({lineNumber}): {field} 必须是有效时间。");
                return false;
            }

            normalizedValue = value;
            return true;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            result.Errors.Add(
                $"{filePath}({lineNumber}): {field} 不能为空。");
            return false;
        }

        normalizedValue = field == "SaveRootPath"
            ? value
            : value.Trim();
        return true;
    }

    private static bool TryNormalizePlcValue(
        string field,
        string value,
        string filePath,
        int lineNumber,
        LegacyConfigImportResult result,
        out string normalizedValue)
    {
        normalizedValue = string.Empty;

        if (field is "RemoteIP" or "LocalIP")
        {
            if (!IPAddress.TryParse(value, out _))
            {
                result.Errors.Add(
                    $"{filePath}({lineNumber}): {field} 必须是有效 IP 地址。");
                return false;
            }

            normalizedValue = value.Trim();
            return true;
        }

        if (field is "RemotePort" or "LocalPort")
        {
            if (!int.TryParse(
                    value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var port)
                || port is < 1 or > 65535)
            {
                result.Errors.Add(
                    $"{filePath}({lineNumber}): {field} 必须是 1 到 65535 之间的整数。");
                return false;
            }

            normalizedValue = port.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        if (field == "IsBindLocal")
        {
            if (!TryNormalizeBoolean(value, out normalizedValue))
            {
                result.Errors.Add(
                    $"{filePath}({lineNumber}): {field} 必须是布尔值。");
                return false;
            }

            return true;
        }

        if (!int.TryParse(
                value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var number))
        {
            result.Errors.Add(
                $"{filePath}({lineNumber}): {field} 必须是整数。");
            return false;
        }

        if ((field is "PlcType" or "PingNum" or "PingTimeOut")
            && number <= 0)
        {
            result.Errors.Add(
                $"{filePath}({lineNumber}): {field} 必须大于零。");
            return false;
        }

        normalizedValue = number.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    private static void MapBoolean(
        IReadOnlyDictionary<string, string> values,
        string field,
        string filePath,
        LegacyConfigImportResult result)
    {
        if (!TryGetXmlValue(values, field, filePath, result, out var source))
        {
            return;
        }

        if (!TryNormalizeBoolean(source, out var normalizedValue))
        {
            result.Errors.Add(
                $"{filePath}: MesParam.{field} 必须是布尔值。");
            return;
        }

        result.Values[$"MesParam.{field}"] = normalizedValue;
    }

    private static void MapPositiveDouble(
        IReadOnlyDictionary<string, string> values,
        string field,
        string filePath,
        LegacyConfigImportResult result)
    {
        if (!TryGetXmlValue(values, field, filePath, result, out var source))
        {
            return;
        }

        if (!double.TryParse(
                source,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var number)
            || number <= 0)
        {
            result.Errors.Add(
                $"{filePath}: MesParam.{field} 必须是大于零的数值。");
            return;
        }

        result.Values[$"MesParam.{field}"] =
            number.ToString(CultureInfo.InvariantCulture);
    }

    private static void MapProductionMode(
        IReadOnlyDictionary<string, string> values,
        string filePath,
        LegacyConfigImportResult result)
    {
        if (!TryGetXmlValue(
                values,
                "ProductionMode",
                filePath,
                result,
                out var source))
        {
            return;
        }

        if (!int.TryParse(
                source,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var productionMode)
            || productionMode is < 1 or > 3)
        {
            result.Errors.Add(
                $"{filePath}: MesParam.ProductionMode 必须是 1、2 或 3。");
            return;
        }

        result.Values["MesParam.ProductionMode"] =
            productionMode.ToString(CultureInfo.InvariantCulture);
    }

    private static void MapIpAddress(
        IReadOnlyDictionary<string, string> values,
        string field,
        string filePath,
        LegacyConfigImportResult result)
    {
        if (!TryGetXmlValue(values, field, filePath, result, out var source))
        {
            return;
        }

        if (!IPAddress.TryParse(source, out _))
        {
            result.Errors.Add(
                $"{filePath}: MesParam.{field} 不是有效 IP 地址。");
            return;
        }

        result.Values[$"MesParam.{field}"] = source.Trim();
    }

    private static void MapIntranetInfoDataList(
        IReadOnlyDictionary<string, XElement> elements,
        string filePath,
        LegacyConfigImportResult result)
    {
        if (!elements.TryGetValue(
                "IntranetInfoDataList",
                out var sourceElement))
        {
            result.DefaultFields.Add(new LegacyConfigFieldReference(
                filePath,
                "IntranetInfoDataList",
                "旧配置缺少该字段，由新配置调用方默认值补齐。"));
            result.Warnings.Add(
                $"{filePath}: 缺少可选字段 IntranetInfoDataList，使用新配置默认值。");
            result.SkippedCount++;
            return;
        }

        var entries = new List<IntranetEntry>();
        foreach (var element in sourceElement.Elements())
        {
            var netIp = GetChildValue(element, "NetIP");
            if (!IPAddress.TryParse(netIp, out _))
            {
                result.Errors.Add(
                    $"{filePath}: IntranetInfoDataList 包含无效的 NetIP。");
                continue;
            }

            entries.Add(new IntranetEntry(
                netIp!.Trim(),
                GetChildValue(element, "ComputerName")?.Trim() ?? string.Empty));
        }

        result.Values["MesParam.IntranetInfoDataList"] =
            JsonSerializer.Serialize(entries);
    }

    private static void MapBatteryNgTypes(
        IReadOnlyDictionary<string, XElement> elements,
        string filePath,
        LegacyConfigImportResult result)
    {
        if (!elements.TryGetValue(
                "BatteryNGTypeList",
                out var sourceElement))
        {
            result.DefaultFields.Add(new LegacyConfigFieldReference(
                filePath,
                "BatteryNGTypeList",
                "旧配置缺少该字段，由新配置调用方默认值补齐。"));
            result.Warnings.Add(
                $"{filePath}: 缺少可选字段 BatteryNGTypeList，使用新配置默认值。");
            result.SkippedCount++;
            return;
        }

        var entries = new List<BatteryNgTypeEntry>();
        var ids = new HashSet<int>();
        foreach (var element in sourceElement.Elements())
        {
            var idText = GetChildValue(element, "Item1");
            if (!int.TryParse(
                    idText,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var id)
                || !ids.Add(id))
            {
                result.Errors.Add(
                    $"{filePath}: BatteryNGTypeList 包含无效或重复的 Item1。");
                continue;
            }

            entries.Add(new BatteryNgTypeEntry(
                id,
                GetChildValue(element, "Item2")?.Trim() ?? string.Empty,
                GetChildValue(element, "Item3")?.Trim() ?? string.Empty));
        }

        result.Values["MesParam.BatteryNGTypeList"] =
            JsonSerializer.Serialize(entries);
    }

    private static bool IsRuntimeMaterialField(string field)
    {
        return field is "AnoCoilCode"
                   or "AnoCoil2Code"
                   or "AnoOrderCode"
                   or "CatCoilCode"
                   or "CatCoil2Code"
                   or "CatOrderCode"
                   or "C_SepaCode"
                   or "D_SepaCode"
                   or "E_SepaCode"
                   or "C_Sepa2Code"
                   or "D_Sepa2Code"
                   or "E_Sepa2Code"
                   or "C_TapeCode"
                   or "D_TapeCode"
                   or "E_TapeCode"
                   or "C_Tape2Code"
                   or "D_Tape2Code"
                   or "E_Tape2Code"
                   or "AnoTabCutCode"
                   or "AnoElecCutCode"
                   or "CatTabCutCode"
                   or "CatElecCutCode"
                   or "C_SepaCutCode"
                   or "D_SepaCutCode"
                   or "E_SepaCutCode"
                   or "CodeTapeCutCode"
               || field.EndsWith("CodeOnlineFlag", StringComparison.Ordinal);
    }

    private static bool TryGetXmlValue(
        IReadOnlyDictionary<string, string> values,
        string field,
        string filePath,
        LegacyConfigImportResult result,
        out string value)
    {
        if (!values.TryGetValue(field, out value!))
        {
            result.DefaultFields.Add(new LegacyConfigFieldReference(
                filePath,
                field,
                "旧配置缺少该字段，由新配置调用方默认值补齐。"));
            result.Warnings.Add(
                $"{filePath}: 缺少可选字段 {field}，使用新配置默认值。");
            result.SkippedCount++;
            value = string.Empty;
            return false;
        }

        return true;
    }

    private static string? GetChildValue(XElement parent, string localName)
    {
        return parent.Elements()
            .FirstOrDefault(element => NameEquals(element, localName))
            ?.Value;
    }

    private static bool TryGetIniValue(
        IniSection section,
        string field,
        string filePath,
        LegacyConfigImportResult result,
        out IniValue value)
    {
        if (!section.Values.TryGetValue(field, out value!))
        {
            result.DefaultFields.Add(new LegacyConfigFieldReference(
                filePath,
                field,
                "旧配置缺少该字段，由新配置调用方默认值补齐。"));
            result.Warnings.Add(
                $"{filePath}: 缺少可选字段 {field}，使用新配置默认值。");
            result.SkippedCount++;
            value = new IniValue(string.Empty, 0);
            return false;
        }

        return true;
    }

    private static void AddUnknownIniWarnings(
        IniSection section,
        IReadOnlyCollection<string> knownFields,
        string filePath,
        LegacyConfigImportResult result)
    {
        foreach (var key in section.Values.Keys)
        {
            if (knownFields.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Warnings.Add(
                $"{filePath}: 未识别的配置键“{key}”已跳过。");
            result.SkippedCount++;
        }
    }

    private static IniDocument? TryReadIni(
        string filePath,
        LegacyConfigImportResult result,
        bool required)
    {
        if (!File.Exists(filePath))
        {
            if (required)
            {
                result.Errors.Add($"旧配置文件不存在：{filePath}");
            }
            else
            {
                result.Warnings.Add(
                    $"旧配置文件不存在，已使用默认值：{filePath}");
            }

            return null;
        }

        try
        {
            var text = ReadTextFile(filePath);
            return ParseIni(text, filePath, result);
        }
        catch (Exception exception)
        {
            result.Errors.Add(
                $"{filePath}: 读取 INI 文件失败：{exception.Message}");
            return null;
        }
    }

    private static IniDocument ParseIni(
        string text,
        string filePath,
        LegacyConfigImportResult result)
    {
        var document = new IniDocument();
        IniSection? currentSection = null;
        using var reader = new StringReader(text);

        for (var lineNumber = 1; ; lineNumber++)
        {
            var line = reader.ReadLine();
            if (line is null)
            {
                break;
            }

            var trimmedLine = line.Trim();
            if (trimmedLine.Length == 0
                || trimmedLine.StartsWith(';')
                || trimmedLine.StartsWith('#'))
            {
                continue;
            }

            if (trimmedLine.StartsWith('[')
                && trimmedLine.EndsWith(']'))
            {
                var sectionName = trimmedLine[1..^1].Trim();
                if (sectionName.Length == 0)
                {
                    throw new FormatException(
                        $"{filePath}({lineNumber}): INI 节名称不能为空。");
                }

                if (!document.Sections.TryGetValue(
                        sectionName,
                        out currentSection))
                {
                    currentSection = new IniSection(sectionName);
                    document.Sections.Add(sectionName, currentSection);
                }

                continue;
            }

            if (currentSection is null)
            {
                throw new FormatException(
                    $"{filePath}({lineNumber}): 配置项必须位于 INI 节内。");
            }

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
            {
                throw new FormatException(
                    $"{filePath}({lineNumber}): 配置项必须使用 key=value 格式。");
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();
            if (key.Length == 0)
            {
                throw new FormatException(
                    $"{filePath}({lineNumber}): 配置键不能为空。");
            }

            if (currentSection.Values.ContainsKey(key))
            {
                result.Warnings.Add(
                    $"{filePath}({lineNumber}): 配置键“{key}”重复，使用最后一次的值。");
            }

            currentSection.Values[key] =
                new IniValue(value, lineNumber);
        }

        return document;
    }

    private static XDocument? TryLoadXml(
        string filePath,
        LegacyConfigImportResult result)
    {
        try
        {
            var text = ReadTextFile(filePath);
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };

            using var stringReader = new StringReader(text);
            using var xmlReader = XmlReader.Create(stringReader, settings);
            return XDocument.Load(xmlReader, LoadOptions.SetLineInfo);
        }
        catch (XmlException exception)
        {
            result.Errors.Add(
                $"{filePath}({exception.LineNumber},{exception.LinePosition}): XML 非法：{exception.Message}");
            return null;
        }
        catch (Exception exception)
        {
            result.Errors.Add(
                $"{filePath}: 读取 XML 文件失败：{exception.Message}");
            return null;
        }
    }

    private static string ReadTextFile(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);

        if (bytes.Length >= 3
            && bytes[0] == 0xEF
            && bytes[1] == 0xBB
            && bytes[2] == 0xBF)
        {
            return new UTF8Encoding(
                    encoderShouldEmitUTF8Identifier: false,
                    throwOnInvalidBytes: true)
                .GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(
                bytes,
                2,
                bytes.Length - 2);
        }

        try
        {
            return new UTF8Encoding(
                    encoderShouldEmitUTF8Identifier: false,
                    throwOnInvalidBytes: true)
                .GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var legacyEncoding = Encoding.GetEncoding(
                936,
                EncoderFallback.ExceptionFallback,
                DecoderFallback.ExceptionFallback);
            return legacyEncoding.GetString(bytes);
        }
    }

    private static bool TryNormalizeBoolean(
        string value,
        out string normalizedValue)
    {
        if (bool.TryParse(value, out var booleanValue))
        {
            normalizedValue = booleanValue.ToString();
            return true;
        }

        if (value == "1")
        {
            normalizedValue = bool.TrueString;
            return true;
        }

        if (value == "0")
        {
            normalizedValue = bool.FalseString;
            return true;
        }

        normalizedValue = string.Empty;
        return false;
    }

    private static bool IsValidConfigurationKey(string key)
    {
        return key.Length > 0
               && (char.IsLetter(key[0]) || key[0] == '_')
               && key.All(character =>
                   char.IsLetterOrDigit(character) || character == '_');
    }

    private static bool NameEquals(XElement element, string localName)
    {
        return element.Name.LocalName.Equals(
            localName,
            StringComparison.Ordinal);
    }

    private sealed class IniDocument
    {
        internal Dictionary<string, IniSection> Sections { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        internal IniSection? GetSection(string sectionName)
        {
            return Sections.TryGetValue(sectionName, out var section)
                ? section
                : null;
        }
    }

    private sealed class IniSection
    {
        internal IniSection(string name)
        {
            Name = name;
        }

        internal string Name { get; }

        internal Dictionary<string, IniValue> Values { get; } =
            new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record IniValue(string Value, int LineNumber);

    private sealed record IntranetEntry(string NetIP, string ComputerName);

    private sealed record BatteryNgTypeEntry(
        int Id,
        string NGCode,
        string NGInfo);
}
