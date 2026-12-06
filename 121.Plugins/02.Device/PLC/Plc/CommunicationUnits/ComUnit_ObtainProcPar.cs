using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 旧 <c>ObtainProcessParDataKit.GetProcessPar()</c> 的 7 项参数转换。
/// </summary>
public sealed record ObtainProcessParameterValues(
	int CatTierStd,
	int AnoTierStd,
	double SepaTensionStd,
	double CatFeedLengthStd,
	double CatCoilTensionStd,
	double AnoFeedLengthStd,
	double AnoCoilTensionStd)
{
	public string[] ToLegacyPlcValues()
	{
		return
		[
			CatTierStd.ToString(CultureInfo.CurrentCulture),
			AnoTierStd.ToString(CultureInfo.CurrentCulture),
			(SepaTensionStd * 100).ToString(
				"f0",
				CultureInfo.CurrentCulture),
			(CatFeedLengthStd * 100).ToString(
				"f0",
				CultureInfo.CurrentCulture),
			(CatCoilTensionStd * 100).ToString(
				"f0",
				CultureInfo.CurrentCulture),
			(AnoFeedLengthStd * 100).ToString(
				"f0",
				CultureInfo.CurrentCulture),
			(AnoCoilTensionStd * 100).ToString(
				"f0",
				CultureInfo.CurrentCulture)
		];
	}
}

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_ObtainProcPar</c> 的单地址参数写回。
/// </summary>
public sealed class ComUnit_ObtainProcPar : ComUnit
{
	private readonly IPlcClient _client;

	public ComUnit_ObtainProcPar(
		IPlcClient client,
		ComUnit_ObtainProcParOptions options)
		: base(
			options?.Key ?? throw new ArgumentNullException(nameof(options)),
			options.Name,
			new[]
			{
				new ComUnitAddressConfiguration(
					nameof(Address_ObtainPar),
					options.Address_ObtainPar?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		Address_ObtainPar = options.Address_ObtainPar;
	}

	public AddrInfo? Address_ObtainPar { get; }

	public ValueTask<bool> WriteAsync(
		ObtainProcessParameterValues values,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(values, nameof(values));
		return WriteAsync(
			string.Empty,
			values.ToLegacyPlcValues(),
			cancellationToken);
	}

	protected override ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return ValueTask.FromResult(false);
	}

	protected override async ValueTask<bool> WriteCoreAsync(
		string result,
		string[]? data,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (data is null
			|| data.Length == 0
			|| !IsConfigured(Address_ObtainPar))
		{
			return false;
		}

		return await _client
			.WriteAsync(
				Address_ObtainPar!,
				string.Join(",", data),
				cancellationToken)
			.ConfigureAwait(false);
	}

	private static bool IsConfigured(AddrInfo? address)
		=> address is not null
			&& !string.IsNullOrEmpty(address.AddrLabel);
}
