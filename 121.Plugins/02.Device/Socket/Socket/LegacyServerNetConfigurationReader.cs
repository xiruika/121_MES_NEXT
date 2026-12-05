using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Mes121.DevicePlugin.Socket;

public static class LegacyServerNetConfigurationReader
{
	public static SocketServerOptions Read(string filePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(filePath, "filePath");
		using FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
		return Read(stream);
	}

	public static SocketServerOptions Read(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream, "stream");
		XmlReaderSettings settings = new XmlReaderSettings
		{
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			IgnoreComments = true,
			IgnoreWhitespace = true
		};
		using XmlReader reader = XmlReader.Create(stream, settings);
		XDocument xDocument = XDocument.Load(reader, LoadOptions.SetLineInfo);
		XElement? root = xDocument.Root;
		if (root == null || !root.Name.LocalName.Equals("NetInfo", StringComparison.Ordinal))
		{
			throw new FormatException("ServerNet.xml 根元素必须是 NetInfo。");
		}
		XElement[] source = root.Elements().ToArray();
		IGrouping<string, XElement>? grouping = source.GroupBy((XElement element) => element.Name.LocalName, StringComparer.Ordinal).FirstOrDefault((IGrouping<string, XElement> group) => group.Count() > 1);
		if (grouping != null)
		{
			throw new FormatException("ServerNet.xml 字段“" + grouping.Key + "”重复出现。");
		}
		string requiredValue = GetRequiredValue(root, "NetIP");
		string requiredValue2 = GetRequiredValue(root, "NetPort");
		if (!int.TryParse(requiredValue2, out var result))
		{
			throw new FormatException("ServerNet.xml 的 NetPort 必须是整数。");
		}
		SocketServerOptions socketServerOptions = new SocketServerOptions
		{
			ListenIp = requiredValue,
			Port = result
		};
		socketServerOptions.Validate();
		return socketServerOptions;
	}

	private static string GetRequiredValue(XElement root, string localName)
	{
		XElement? xElement = root.Elements().FirstOrDefault((XElement item) => item.Name.LocalName.Equals(localName, StringComparison.Ordinal));
		if (xElement == null)
		{
			throw new FormatException("ServerNet.xml 缺少字段“" + localName + "”。");
		}
		string text = xElement.Value.Trim();
		if (text.Length == 0)
		{
			throw new FormatException("ServerNet.xml 字段“" + localName + "”不能为空。");
		}
		return text;
	}
}
