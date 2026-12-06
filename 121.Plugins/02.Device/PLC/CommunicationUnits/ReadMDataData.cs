using System.Globalization;

namespace Mes121.DevicePlugin.Plc;

public enum EMDataType
{
	Coil,
	Battery,
	Exclude
}

public sealed record ReadMDataReceivedData(
	DateTimeOffset Time,
	EMDataType DataType,
	string[] Values,
	ReadMDataConvertedData ConvertedData);

public abstract class ReadMDataConvertedData
{
}

public sealed class DiecuttingReadData : ReadMDataConvertedData
{
	public string? EquipID { get; set; }

	public string? Operator { get; set; }

	public string? OrderCode { get; set; }

	public string? ElecID { get; set; }

	public string? Polarity { get; set; }

	public string? ProductTime { get; set; }

	public string? FeedingTime { get; set; }

	public string? CoilCode { get; set; }

	public string? ElecCutterCode { get; set; }

	public string? TabCutterCode { get; set; }

	public string? PolarityResult { get; set; }

	public string? CoilTension { get; set; }

	public string? CutterNum { get; set; }

	public string? ElecCutterNum { get; set; }

	public string? TabCutterNum { get; set; }

	public string? ElecHeadWidth { get; set; }

	public string? ElecTailWidth { get; set; }

	public string? ElecLeftHeight { get; set; }

	public string? ElecRightHeight { get; set; }

	public string? TabHeadWidth { get; set; }

	public string? TabTailWidth { get; set; }

	public string? TabHeight { get; set; }

	public string? LongShoulder { get; set; }

	public string? ShortShoulder { get; set; }

	public string? SizeResult { get; set; }

	public string? DefectResult { get; set; }

	public string? FrontCoatHeight { get; set; }

	public string? BackCoatHeight { get; set; }

	public string? FrontDustSpeed { get; set; }

	public string? FrontIonicVoltage { get; set; }

	public string? BackDustSpeed { get; set; }

	public string? BackIonicVoltage { get; set; }
}

public sealed class LaminationReadData : ReadMDataConvertedData
{
	public string? EquipID { get; set; }

	public string? Operator { get; set; }

	public string? OrderCode { get; set; }

	public string? ElecID { get; set; }

	public string? Polarity { get; set; }

	public string? ProductTime { get; set; }

	public string? BatteryCode { get; set; }

	public string? AnoCoilCode { get; set; }

	public string? CatCoilCode { get; set; }

	public string? SepaCoilCode { get; set; }

	public string? BlueTapeCode1 { get; set; }

	public string? BlueTapeCode2 { get; set; }

	public string? CutterPressure { get; set; }

	public string? SepaTension { get; set; }

	public string? EquipNumber { get; set; }

	public string? Station { get; set; }

	public string? ElecTier { get; set; }

	public string? CatTier { get; set; }

	public string? AnoTier { get; set; }

	public string? AnoToCat_LeftUp_U { get; set; }

	public string? AnoToCat_LeftUp_L { get; set; }

	public string? AnoToCat_RightUp_U { get; set; }

	public string? AnoToCat_RightUp_R { get; set; }

	public string? AnoToCat_LeftDo_D { get; set; }

	public string? AnoToCat_LeftDo_L { get; set; }

	public string? AnoToCat_RightDo_D { get; set; }

	public string? AnoToCat_RightDo_R { get; set; }

	public string? CatToSepa_LeftUp_U { get; set; }

	public string? CatToSepa_LeftUp_L { get; set; }

	public string? CatToSepa_RightUp_U { get; set; }

	public string? CatToSepa_RightUp_R { get; set; }

	public string? CatToSepa_LeftDo_D { get; set; }

	public string? CatToSepa_LeftDo_L { get; set; }

	public string? CatToSepa_RightDo_D { get; set; }

	public string? CatToSepa_RightDo_R { get; set; }

	public string? AdjacentElec_LeftUp_U { get; set; }

	public string? AdjacentElec_LeftUp_L { get; set; }

	public string? AdjacentElec_RightUp_U { get; set; }

	public string? AdjacentElec_RightUp_R { get; set; }

	public string? AdjacentElec_LeftDo_D { get; set; }

	public string? AdjacentElec_LeftDo_L { get; set; }

	public string? AdjacentElec_RightDo_D { get; set; }

	public string? AdjacentElec_RightDo_R { get; set; }

	public string? DustSpeed { get; set; }

	public string? IonicVoltage { get; set; }

	public string? SepaCutterLife { get; set; }

	public string? CutterLife_1 { get; set; }

	public string? CutterLife_2 { get; set; }

	public string? CutterLife_3 { get; set; }

	public string? CutterLife_4 { get; set; }

	public string? TapeCutterLife { get; set; }

	public string? CurTierAlignResult { get; set; }

	public string? BatteryAlignResult { get; set; }

	public string? PolarityResult { get; set; }

	public string? CoilTension { get; set; }

	public string? FeedLength { get; set; }

	public string? CutterNum { get; set; }

	public string? ElecHeadWidth { get; set; }

	public string? ElecTailWidth { get; set; }

	public string? ElecLeftHeight { get; set; }

	public string? ElecRightHeight { get; set; }

	public string? TabHeadWidth { get; set; }

	public string? TabTailWidth { get; set; }

	public string? TabHeight { get; set; }

	public string? LongShoulder { get; set; }

	public string? ShortShoulder { get; set; }

	public string? SizeResult { get; set; }

	public string? DefectResult { get; set; }

	public string? FrontCoatHeight { get; set; }

	public string? BackCoatHeight { get; set; }

	public string? FrontDustSpeed { get; set; }

	public string? FrontIonicVoltage { get; set; }

	public string? BackDustSpeed { get; set; }

	public string? BackIonicVoltage { get; set; }
}

public sealed class ExcludeInfoReadData : ReadMDataConvertedData
{
	public string? EquipID { get; set; }

	public string? Operator { get; set; }

	public string? OrderCode { get; set; }

	public string? ElecID { get; set; }

	public string? Polarity { get; set; }

	public string? CoilCode { get; set; }

	public string? Time { get; set; }

	public string? Station { get; set; }

	public string? Reason { get; set; }

	public string? Remark { get; set; }
}

internal static class LegacyReadMDataConverter
{
	public static ReadMDataConvertedData? Convert(
		EMDataType dataType,
		string[] values)
	{
		return dataType switch
		{
			EMDataType.Coil => CreateDiecuttingData(values),
			EMDataType.Battery => CreateLaminationData(values),
			EMDataType.Exclude => CreateExcludeInfoData(values),
			_ => null
		};
	}

	private static DiecuttingReadData CreateDiecuttingData(
		string[] value)
	{
		var data = new DiecuttingReadData();
		try
		{
			if (value.Length < 32)
			{
				return data;
			}

			data.EquipID = value[0];
			data.ProductTime = value[1];
			data.Operator = value[2];
			data.OrderCode = value[3];
			data.FeedingTime = value[4];
			data.CoilCode = value[5];
			data.ElecCutterCode = value[6];
			data.TabCutterCode = value[7];
			data.PolarityResult = value[8] == "1" ? "OK" : "NG";
			data.CoilTension = Scale(value[9]);
			data.CutterNum = value[10];
			data.ElecCutterNum = value[11];
			data.TabCutterNum = value[12];
			data.ElecHeadWidth = Scale(value[13]);
			data.ElecTailWidth = Scale(value[14]);
			data.ElecLeftHeight = Scale(value[15]);
			data.ElecRightHeight = Scale(value[16]);
			data.TabHeadWidth = Scale(value[17]);
			data.TabTailWidth = Scale(value[18]);
			data.TabHeight = Scale(value[19]);
			data.LongShoulder = Scale(value[20]);
			data.ShortShoulder = Scale(value[21]);
			data.SizeResult = value[22] == "1" ? "OK" : "NG";
			data.DefectResult = LegacyReasonMaps.GetDefect(
				int.Parse(value[23], CultureInfo.CurrentCulture));
			data.FrontCoatHeight = Scale(value[24]);
			data.BackCoatHeight = Scale(value[25]);
			data.FrontDustSpeed = Scale(value[26]);
			data.FrontIonicVoltage = Scale(value[27]);
			data.BackDustSpeed = Scale(value[28]);
			data.BackIonicVoltage = Scale(value[29]);
			data.ElecID = value[30];
			data.Polarity = value[31] == "1" ? "正极" : "负极";
		}
		catch
		{
		}
		return data;
	}

	private static LaminationReadData CreateLaminationData(
		string[] value)
	{
		var data = new LaminationReadData();
		try
		{
			if (value.Length < 43)
			{
				return data;
			}

			data.EquipID = value[0];
			data.ProductTime = value[1];
			data.Operator = value[2];
			data.OrderCode = value[3];
			data.BatteryCode = value[4];
			data.AnoCoilCode = value[5];
			data.CatCoilCode = value[6];
			data.SepaCoilCode = value[7];
			data.BlueTapeCode1 = value[8];
			data.BlueTapeCode2 = value[9];
			data.CutterPressure = Scale(value[10]);
			data.SepaTension = Scale(value[11]);
			data.EquipNumber = value[12] + "#";
			data.Station = value[13] switch
			{
				"1" => "C",
				"2" => "D",
				_ => "E"
			};
			data.ElecTier = value[14];

			data.AnoToCat_LeftUp_U = Scale(value[18]);
			data.AnoToCat_LeftUp_L = Scale(value[17]);
			data.AnoToCat_RightUp_U = Scale(value[20]);
			data.AnoToCat_RightUp_R = Scale(value[19]);
			data.AnoToCat_LeftDo_D = Scale(value[16]);
			data.AnoToCat_LeftDo_L = Scale(value[15]);
			data.AnoToCat_RightDo_D = Scale(value[22]);
			data.AnoToCat_RightDo_R = Scale(value[21]);

			if (value[40] == "1")
			{
				data.CatToSepa_LeftUp_U = "/";
				data.CatToSepa_LeftUp_L = "/";
				data.CatToSepa_RightUp_U = "/";
				data.CatToSepa_RightUp_R = "/";
				data.CatToSepa_LeftDo_D = "/";
				data.CatToSepa_LeftDo_L = "/";
				data.CatToSepa_RightDo_D = "/";
				data.CatToSepa_RightDo_R = "/";
			}
			else
			{
				data.CatToSepa_LeftUp_U = Scale(value[26]);
				data.CatToSepa_LeftUp_L = Scale(value[25]);
				data.CatToSepa_RightUp_U = Scale(value[28]);
				data.CatToSepa_RightUp_R = Scale(value[27]);
				data.CatToSepa_LeftDo_D = Scale(value[24]);
				data.CatToSepa_LeftDo_L = Scale(value[23]);
				data.CatToSepa_RightDo_D = Scale(value[30]);
				data.CatToSepa_RightDo_R = Scale(value[29]);
			}

			if (value.Length >= 51)
			{
				data.AdjacentElec_LeftUp_U = Scale(value[46]);
				data.AdjacentElec_LeftUp_L = Scale(value[45]);
				data.AdjacentElec_RightUp_U = Scale(value[48]);
				data.AdjacentElec_RightUp_R = Scale(value[47]);
				data.AdjacentElec_LeftDo_D = Scale(value[44]);
				data.AdjacentElec_LeftDo_L = Scale(value[43]);
				data.AdjacentElec_RightDo_D = Scale(value[50]);
				data.AdjacentElec_RightDo_R = Scale(value[49]);
			}

			data.DustSpeed = Scale(value[31]);
			data.IonicVoltage = Scale(value[32]);
			data.SepaCutterLife = value[33];
			data.CutterLife_1 = value[34];
			data.CutterLife_2 = value[35];
			data.CutterLife_3 = value[36];
			data.CutterLife_4 = value[37];
			data.TapeCutterLife = value[38];
			data.ElecID = value[39];
			data.Polarity = value[40] == "1" ? "正极" : "负极";
			data.CurTierAlignResult = value[41] == "0" ? "OK" : "NG";
			data.BatteryAlignResult = value[42] == "0" ? "OK" : "NG";

			if (value.Length >= 72)
			{
				data.PolarityResult =
					value[51] == "1" ? "OK" : "NG";
				data.CoilTension = Scale(value[52]);
				data.FeedLength = Scale(value[53]);
				data.CutterNum = value[54];
				data.FrontCoatHeight = Scale(value[55]);
				data.BackCoatHeight = Scale(value[56]);
				data.ElecHeadWidth = Scale(value[57]);
				data.ElecTailWidth = Scale(value[58]);
				data.ElecLeftHeight = Scale(value[59]);
				data.ElecRightHeight = Scale(value[60]);
				data.TabHeadWidth = Scale(value[61]);
				data.TabTailWidth = Scale(value[62]);
				data.TabHeight = Scale(value[63]);
				data.LongShoulder = Scale(value[64]);
				data.ShortShoulder = Scale(value[65]);
				data.SizeResult = value[66] == "1" ? "OK" : "NG";
				data.DefectResult = LegacyReasonMaps.GetDefect(
					int.Parse(value[67], CultureInfo.CurrentCulture));
				data.FrontDustSpeed = Scale(value[68]);
				data.FrontIonicVoltage = Scale(value[69]);
				data.BackDustSpeed = Scale(value[70]);
				data.BackIonicVoltage = Scale(value[71]);
			}

			if (value.Length >= 74)
			{
				data.CatTier = value[72];
				data.AnoTier = value[73];
			}
		}
		catch
		{
		}
		return data;
	}

	private static ExcludeInfoReadData CreateExcludeInfoData(
		string[] value)
	{
		var data = new ExcludeInfoReadData();
		try
		{
			if (value.Length < 9)
			{
				return data;
			}

			data.EquipID = value[0];
			data.Operator = value[1];
			data.OrderCode = value[2];
			data.CoilCode = value[3];
			data.Time = value[4];
			data.Polarity = value[5] == "1" ? "正极" : "负极";
			data.Remark = value[7];
			data.ElecID = value[8];

			switch (value[6])
			{
				case "1":
					data.Station = "线扫";
					data.Reason = LegacyReasonMaps.GetDefect(
						int.Parse(
							value[7],
							CultureInfo.CurrentCulture));
					break;
				case "2":
					data.Station = "尺寸";
					data.Reason = LegacyReasonMaps.GetSize(
						int.Parse(
							value[7],
							CultureInfo.CurrentCulture));
					break;
				case "3":
					data.Station = "C预定位";
					data.Reason = LegacyReasonMaps.GetRectify(
						int.Parse(
							value[7],
							CultureInfo.CurrentCulture));
					break;
				case "4":
					data.Station = "C对齐度";
					data.Reason = LegacyReasonMaps.GetAlign(
						int.Parse(
							value[7],
							CultureInfo.CurrentCulture));
					break;
				case "5":
					data.Station = "D预定位";
					data.Reason = LegacyReasonMaps.GetRectify(
						int.Parse(
							value[7],
							CultureInfo.CurrentCulture));
					break;
				case "6":
					data.Station = "D对齐度";
					data.Reason = LegacyReasonMaps.GetAlign(
						int.Parse(
							value[7],
							CultureInfo.CurrentCulture));
					break;
				case "7":
					data.Station = "E预定位";
					data.Reason = LegacyReasonMaps.GetRectify(
						int.Parse(
							value[7],
							CultureInfo.CurrentCulture));
					break;
				case "8":
					data.Station = "E对齐度";
					data.Reason = LegacyReasonMaps.GetAlign(
						int.Parse(
							value[7],
							CultureInfo.CurrentCulture));
					break;
			}
		}
		catch
		{
		}
		return data;
	}

	private static string Scale(string value)
	{
		return (
			int.Parse(value, CultureInfo.CurrentCulture)
			/ 100.0
		).ToString("f2", CultureInfo.CurrentCulture);
	}
}

internal static class LegacyReasonMaps
{
	private static readonly IReadOnlyDictionary<int, string>
		RectifyReasons = new Dictionary<int, string>
		{
			[-1] = "接收数据超时",
			[-2] = "真空报警",
			[1] = "找边失败",
			[2] = "首检极片直角NG",
			[3] = "极片圆角NG",
			[4] = "极片宽度NG",
			[5] = "极片高度NG",
			[6] = "极片对角线NG",
			[7] = "极耳尺寸NG",
			[8] = "极耳反向",
			[9] = "极耳翻折",
			[10] = "纠偏超限",
			[11] = "Mark点超限",
			[12] = "复检超限",
			[13] = "无极片",
			[14] = "放片超限",
			[15] = "极片状态不稳",
			[16] = "极片找边错位",
			[17] = "极片双张",
			[18] = "外物遮挡",
			[19] = "极片掉片",
			[20] = "复检极片直角NG",
			[255] = "其他异常"
		};

	private static readonly IReadOnlyDictionary<int, string>
		AlignReasons = new Dictionary<int, string>
		{
			[-1] = "接收数据超时",
			[-2] = "真空报警",
			[1] = "极片角点X偏移超限",
			[2] = "极片角点Y偏移超限",
			[3] = "隔膜角点X偏移超限",
			[4] = "隔膜角点Y偏移超限",
			[5] = "白边角点偏移超限",
			[6] = "隔膜到极片间距X NG",
			[7] = "隔膜到极片间距Y NG",
			[8] = "极片到极片间距X NG",
			[9] = "极片到极片间距Y NG",
			[10] = "隔膜到白边间距 NG",
			[11] = "极片X方向整体对齐度NG",
			[12] = "极片Y方向整体对齐度NG",
			[13] = "隔膜X方向整体对齐度NG",
			[14] = "隔膜Y方向整体对齐度NG",
			[15] = "极片直角NG",
			[16] = "极片宽度NG",
			[17] = "极片高度NG",
			[18] = "极片翻折",
			[19] = "Mark点超限",
			[20] = "无极片",
			[21] = "极片掉片",
			[22] = "极片双张",
			[23] = "相邻同极性间距X NG",
			[24] = "相邻同极性间距Y NG",
			[255] = "其他异常"
		};

	private static readonly IReadOnlyDictionary<int, string>
		DefectReasons = new Dictionary<int, string>
		{
			[-1] = "接收数据超时",
			[-2] = "真空报警",
			[1] = "极片找边失败",
			[2] = "带料找边失败",
			[3] = "白边找边失败",
			[4] = "极片胶带",
			[5] = "单面涂布或粘辊",
			[6] = "未辊压",
			[7] = "露箔",
			[8] = "破损",
			[9] = "边缘掉粉",
			[10] = "边缘裂纹",
			[11] = "横向划痕",
			[12] = "竖向划痕",
			[13] = "白斑或突出",
			[14] = "黑斑或气泡",
			[15] = "带料缺陷",
			[16] = "白边缺陷",
			[17] = "带料高度",
			[18] = "白边宽度",
			[19] = "极片头宽",
			[20] = "极片尾宽",
			[21] = "极片下高",
			[22] = "极片上高",
			[23] = "极耳喷码",
			[24] = "极耳未裁断",
			[25] = "无极片",
			[26] = "极片缺片",
			[27] = "极片跑偏",
			[28] = "碎屑或掉粉",
			[29] = "上线扫检测NG",
			[30] = "尺寸检测NG",
			[31] = "极片接带",
			[255] = "其他异常"
		};

	private static readonly IReadOnlyDictionary<int, string>
		SizeReasons = new Dictionary<int, string>
		{
			[-1] = "接收数据超时",
			[-2] = "真空报警",
			[1] = "极耳翻折",
			[2] = "极片圆角",
			[3] = "极片V角",
			[4] = "极片直角",
			[5] = "极片宽度",
			[6] = "极片高度",
			[7] = "涂布高度",
			[8] = "极片对角",
			[9] = "陶瓷边宽",
			[10] = "极耳宽度",
			[11] = "极耳高度",
			[12] = "极耳带料",
			[13] = "极耳肩宽",
			[14] = "无极片",
			[15] = "找边失败",
			[16] = "极片跑偏",
			[17] = "极片异物",
			[18] = "极片缺片",
			[19] = "极片接带",
			[255] = "其他异常"
		};

	public static string GetRectify(int reason)
		=> RectifyReasons.GetValueOrDefault(reason, "-");

	public static string GetAlign(int reason)
		=> AlignReasons.GetValueOrDefault(reason, "-");

	public static string GetDefect(int reason)
		=> DefectReasons.GetValueOrDefault(reason, "-");

	public static string GetSize(int reason)
		=> SizeReasons.GetValueOrDefault(reason, "-");
}
