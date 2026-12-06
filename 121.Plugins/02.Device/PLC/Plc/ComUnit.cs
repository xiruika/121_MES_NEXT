using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Mes121.DevicePlugin.Plc;

public abstract class ComUnit : IPlcCommunicationUnit
{
	private readonly IReadOnlyList<ComUnitAddressConfiguration> _addresses;

	private int _isEnabled;

	private int _state = 0;

	private ComUnitError? _lastError;

	public string Key { get; }

	public string Name { get; }

	public bool IsEnabled
	{
		get
		{
			return Volatile.Read(in _isEnabled) != 0;
		}
		set
		{
			Volatile.Write(ref _isEnabled, value ? 1 : 0);
		}
	}

	public IReadOnlyList<ComUnitAddressConfiguration> Addresses => _addresses;

	public ComUnitRuntimeState State => (ComUnitRuntimeState)Volatile.Read(in _state);

	public ComUnitError? LastError => Volatile.Read(in _lastError);

	protected ComUnit(string key, string name, IEnumerable<ComUnitAddressConfiguration>? addresses = null, bool isEnabled = true)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key, "key");
		ArgumentException.ThrowIfNullOrWhiteSpace(name, "name");
		ComUnitAddressConfiguration[] array = addresses?.ToArray() ?? Array.Empty<ComUnitAddressConfiguration>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		ComUnitAddressConfiguration[] array2 = array;
		foreach (ComUnitAddressConfiguration comUnitAddressConfiguration in array2)
		{
			if ((object)comUnitAddressConfiguration == null)
			{
				throw new ArgumentException("地址配置集合不能包含 null。", "addresses");
			}
			if (!hashSet.Add(comUnitAddressConfiguration.Name))
			{
				throw new ArgumentException("地址配置 '" + comUnitAddressConfiguration.Name + "' 已被添加。", "addresses");
			}
		}
		Key = key;
		Name = name;
		_addresses = Array.AsReadOnly(array);
		_isEnabled = (isEnabled ? 1 : 0);
	}

	public ComUnitAddressConfiguration? FindAddress(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name, "name");
		foreach (ComUnitAddressConfiguration address in _addresses)
		{
			if (string.Equals(address.Name, name, StringComparison.Ordinal))
			{
				return address;
			}
		}
		return null;
	}

	public async ValueTask<bool> ExecuteAsync(
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (!IsEnabled || State == ComUnitRuntimeState.Stopped)
		{
			return false;
		}
		SetState(ComUnitRuntimeState.Running);
		try
		{
			var result = await ExecuteCoreAsync(cancellationToken)
				.ConfigureAwait(continueOnCapturedContext: false);
			if (!result)
			{
				MarkFailed(ComUnitOperation.Execute);
				return false;
			}

			MarkSucceeded();
			return true;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			SetState(ComUnitRuntimeState.Idle);
			throw;
		}
		catch (Exception exception)
		{
			MarkFaulted(ComUnitOperation.Execute, exception);
			throw;
		}
	}

	public async ValueTask<bool> WriteAsync(
		string result,
		string[]? data,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(result, "result");
		cancellationToken.ThrowIfCancellationRequested();
		if (!IsEnabled || State == ComUnitRuntimeState.Stopped)
		{
			return false;
		}
		SetState(ComUnitRuntimeState.Running);
		try
		{
			var writeSucceeded = await WriteCoreAsync(
					result,
					data,
					cancellationToken)
				.ConfigureAwait(continueOnCapturedContext: false);
			if (!writeSucceeded)
			{
				MarkFailed(ComUnitOperation.Write);
				return false;
			}

			MarkSucceeded();
			return true;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			SetState(ComUnitRuntimeState.Idle);
			throw;
		}
		catch (Exception exception)
		{
			MarkFaulted(ComUnitOperation.Write, exception);
			throw;
		}
	}

	public async ValueTask StopAsync(CancellationToken cancellationToken)
	{
		if (State == ComUnitRuntimeState.Stopped)
		{
			return;
		}
		cancellationToken.ThrowIfCancellationRequested();
		SetState(ComUnitRuntimeState.Stopped);
		try
		{
			await StopCoreAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			Volatile.Write(
				ref _lastError,
				new ComUnitError(
					Key,
					ComUnitOperation.Stop,
					exception,
					DateTimeOffset.UtcNow));
			throw;
		}
	}

	protected abstract ValueTask<bool> ExecuteCoreAsync(
		CancellationToken cancellationToken);

	protected abstract ValueTask<bool> WriteCoreAsync(
		string result,
		string[]? data,
		CancellationToken cancellationToken);

	protected virtual ValueTask StopCoreAsync(CancellationToken cancellationToken)
	{
		return ValueTask.CompletedTask;
	}

	private void MarkSucceeded()
	{
		Volatile.Write(ref _lastError, null);
		SetState(ComUnitRuntimeState.Idle);
	}

	private void MarkFaulted(ComUnitOperation operation, Exception exception)
	{
		Volatile.Write(
			ref _lastError,
			new ComUnitError(
				Key,
				operation,
				exception,
				DateTimeOffset.UtcNow));
		SetState(ComUnitRuntimeState.Faulted);
	}

	private void MarkFailed(ComUnitOperation operation)
	{
		var exception = new InvalidOperationException(
			$"PLC 通讯单元 '{Key}'（{Name}）的 "
			+ $"{operation} 操作返回 false。");
		MarkFaulted(operation, exception);
	}

	private void SetState(ComUnitRuntimeState state)
	{
		Volatile.Write(ref _state, (int)state);
	}
}
