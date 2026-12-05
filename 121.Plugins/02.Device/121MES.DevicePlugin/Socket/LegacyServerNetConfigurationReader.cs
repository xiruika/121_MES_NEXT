using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace Mes121.DevicePlugin.Socket;

/// <summary>
/// 读取旧 ServerNet.xml 中的服务端 IP 和端口。
/// </summary>
public static class LegacyServerNetConfigurationReader
{
    /// <summary>
    /// 从文件读取旧 ServerNet.xml。
    /// </summary>
    /// <param name="filePath">配置文件路径。</param>
    /// <returns>Socket 服务端参数。</returns>
    public static SocketServerOptions Read(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);
        return Read(stream);
    }

    /// <summary>
    /// 从数据流读取旧 ServerNet.xml。
    /// </summary>
    /// <param name="stream">XML 数据流。</param>
    /// <returns>Socket 服务端参数。</returns>
    public static SocketServerOptions Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true
        };

        using var reader = XmlReader.Create(stream, settings);
        var document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        var root = document.Root;

        if (root is null
            || !root.Name.LocalName.Equals(
                "NetInfo",
                StringComparison.Ordinal))
        {
            throw new FormatException(
                "ServerNet.xml 根元素必须是 NetInfo。");
        }

        var elements = root.Elements().ToArray();
        var duplicate = elements
            .GroupBy(
                element => element.Name.LocalName,
                StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new FormatException(
                $"ServerNet.xml 字段“{duplicate.Key}”重复出现。");
        }

        var netIp = GetRequiredValue(root, "NetIP");
        var netPortText = GetRequiredValue(root, "NetPort");

        if (!int.TryParse(netPortText, out var netPort))
        {
            throw new FormatException(
                "ServerNet.xml 的 NetPort 必须是整数。");
        }

        var options = new SocketServerOptions
        {
            ListenIp = netIp,
            Port = netPort
        };
        options.Validate();
        return options;
    }

    private static string GetRequiredValue(
        XElement root,
        string localName)
    {
        var element = root.Elements().FirstOrDefault(
            item => item.Name.LocalName.Equals(
                localName,
                StringComparison.Ordinal));
        if (element is null)
        {
            throw new FormatException(
                $"ServerNet.xml 缺少字段“{localName}”。");
        }

        var value = element.Value.Trim();
        if (value.Length == 0)
        {
            throw new FormatException(
                $"ServerNet.xml 字段“{localName}”不能为空。");
        }

        return value;
    }
}
