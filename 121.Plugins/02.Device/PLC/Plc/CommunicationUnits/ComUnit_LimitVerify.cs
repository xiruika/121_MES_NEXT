using System;
using System.Threading;
using System.Threading.Tasks;
using PLC;

namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 迁移旧 <c>ComModule.ComUnit_LimitVerify</c> 的 PLC 触发、
/// 账号读取、注销和结果回写语义。身份校验由 Access 插件处理。
/// </summary>
public sealed class ComUnit_LimitVerify : ComUnit
{
	private readonly IPlcClient _client;

	private readonly TimeProvider _timeProvider;

	public ComUnit_LimitVerify(
		IPlcClient client,
		ComUnit_LimitVerifyOptions options,
		TimeProvider? timeProvider = null)
		: base(
			options?.Key ?? throw new ArgumentNullException(nameof(options)),
			options.Name,
			new[]
			{
				new ComUnitAddressConfiguration(
					nameof(Address_Verify),
					options.Address_Verify?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_Logout),
					options.Address_Logout?.AddrLabel,
					ComUnitAddressAccess.ReadWrite),
				new ComUnitAddressConfiguration(
					nameof(Address_UserID),
					options.Address_UserID?.AddrLabel,
					ComUnitAddressAccess.Read),
				new ComUnitAddressConfiguration(
					nameof(Address_Result),
					options.Address_Result?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_Limit),
					options.Address_Limit?.AddrLabel,
					ComUnitAddressAccess.Write),
				new ComUnitAddressConfiguration(
					nameof(Address_UserName),
					options.Address_UserName?.AddrLabel,
					ComUnitAddressAccess.Write)
			})
	{
		ArgumentNullException.ThrowIfNull(client, nameof(client));
		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
		Address_Verify = options.Address_Verify;
		Address_Logout = options.Address_Logout;
		Address_UserID = options.Address_UserID;
		ID_MaxLength = options.ID_MaxLength;
		IsSendResult = options.IsSendResult;
		Address_Result = options.Address_Result;
		IsSendLimit = options.IsSendLimit;
		Address_Limit = options.Address_Limit;
		IsSendUserName = options.IsSendUserName;
		Address_UserName = options.Address_UserName;
	}

	public AddrInfo? Address_Verify { get; }

	public AddrInfo? Address_Logout { get; }

	public AddrInfo? Address_UserID { get; }

	public int ID_MaxLength { get; set; }

	public bool IsSendResult { get; set; }

	public AddrInfo? Address_Result { get; }

	public bool IsSendLimit { get; set; }

	public AddrInfo? Address_Limit { get; }

	public bool IsSendUserName { get; set; }

	public AddrInfo? Address_UserName { get; }

	/// <summary>
	/// 账号长度有效时发布给 Access 插件。订阅方完成登录与权限判定后，
	/// 通过所属端口的写队列调用本单元的 <see cref="ComUnit.WriteAsync"/>。
	/// </summary>
	public event Action<LimitVerifyRequestedData>? VerifyRequested;

	/// <summary>
	/// 注销触发复位成功后发布给 Access 插件。
	/// </summary>
	public event Action<LimitLogoutRequestedData>? LogoutRequested;

	protected override async ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var ret = true;

		if (IsConfigured(Address_Verify))
		{
			var readResult = await _client
				.ReadAsync(Address_Verify!, cancellationToken)
				.ConfigureAwait(false);
			var flag = readResult.Succeeded;

			if (flag
				&& readResult.Values.Length > 0
				&& readResult.Values[0] is int state)
			{
				if (state == 1)
				{
					flag = await _client
						.WriteAsync(
							Address_Verify!,
							"0",
							cancellationToken)
						.ConfigureAwait(false);

					if (flag && IsConfigured(Address_UserID))
					{
						var accountResult = await _client
							.ReadAsync(
								Address_UserID!,
								cancellationToken)
							.ConfigureAwait(false);
						flag = accountResult.Succeeded;

						if (flag
							&& accountResult.Values.Length > 0
							&& accountResult.Values[0]
								is string account)
						{
							if (account.Length > ID_MaxLength)
							{
								flag = IsConfigured(Address_Result)
									&& await _client
										.WriteAsync(
											Address_Result!,
											"3",
											cancellationToken)
										.ConfigureAwait(false);
							}
							else
							{
								VerifyRequested?.Invoke(
									new LimitVerifyRequestedData(
										account,
										_timeProvider.GetUtcNow()));
							}
						}
					}
					else if (flag)
					{
						flag = false;
					}
				}

				ret = flag;
			}
			else
			{
				ret = false;
			}
		}

		if (IsConfigured(Address_Logout))
		{
			var readResult = await _client
				.ReadAsync(Address_Logout!, cancellationToken)
				.ConfigureAwait(false);
			var flag = readResult.Succeeded;

			if (flag
				&& readResult.Values.Length > 0
				&& readResult.Values[0] is int state)
			{
				if (state == 1)
				{
					var resetSucceeded = await _client
						.WriteAsync(
							Address_Logout!,
							"0",
							cancellationToken)
						.ConfigureAwait(false);

					if (resetSucceeded)
					{
						LogoutRequested?.Invoke(
							new LimitLogoutRequestedData(
								_timeProvider.GetUtcNow()));
						flag = await WriteBackAsync(
								"1",
								["-1", "未登录"],
								cancellationToken)
							.ConfigureAwait(false);
					}
				}

				ret = flag && ret;
			}
			else
			{
				ret = false;
			}
		}
		return ret;
	}

	protected override ValueTask<bool> WriteCoreAsync(
		string result,
		string[]? data,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return WriteBackAsync(result, data, cancellationToken);
	}

	private async ValueTask<bool> WriteBackAsync(
		string result,
		string[]? data,
		CancellationToken cancellationToken)
	{
		var ret = true;

		if (!string.IsNullOrEmpty(result) && result == "1")
		{
			if (IsSendLimit)
			{
				if (IsConfigured(Address_Limit)
					&& data is { Length: >= 2 })
				{
					ret = await _client
						.WriteAsync(
							Address_Limit!,
							data[0],
							cancellationToken)
						.ConfigureAwait(false);
				}
				else
				{
					ret = false;
				}
			}

			if (IsSendUserName)
			{
				if (IsConfigured(Address_UserName)
					&& data is { Length: >= 2 })
				{
					ret = await _client
						.WriteAsync(
							Address_UserName!,
							data[1],
							cancellationToken)
						.ConfigureAwait(false) && ret;
				}
				else
				{
					ret = false;
				}
			}
		}

		if (IsSendResult)
		{
			if (IsConfigured(Address_Result)
				&& !string.IsNullOrEmpty(result))
			{
				ret = await _client
					.WriteAsync(
						Address_Result!,
						result,
						cancellationToken)
					.ConfigureAwait(false) && ret;
			}
			else
			{
				ret = false;
			}
		}

		return ret;
	}

	private static bool IsConfigured(AddrInfo? address)
		=> address is not null
			&& !string.IsNullOrEmpty(address.AddrLabel);
}
