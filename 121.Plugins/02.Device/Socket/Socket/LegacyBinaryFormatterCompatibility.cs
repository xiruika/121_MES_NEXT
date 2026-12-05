using System;

namespace Mes121.DevicePlugin.Socket;

public static class LegacyBinaryFormatterCompatibility
{
	private static readonly object SyncRoot = new object();

	private static int _activeLeaseCount;

	private static bool _enabledByLease;

	public const string SwitchName = "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization";

	public static bool IsEnabled
	{
		get
		{
			bool isEnabled;
			return AppContext.TryGetSwitch("System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization", out isEnabled) & isEnabled;
		}
	}

	internal static bool Acquire()
	{
		lock (SyncRoot)
		{
			bool isEnabled = IsEnabled;
			if (_activeLeaseCount == 0)
			{
				_enabledByLease = !isEnabled;
			}
			if (!isEnabled)
			{
				SetSwitch(isEnabled: true);
			}
			_activeLeaseCount++;
			return !isEnabled;
		}
	}

	internal static bool Release()
	{
		lock (SyncRoot)
		{
			if (_activeLeaseCount == 0)
			{
				return false;
			}
			_activeLeaseCount--;
			if (_activeLeaseCount > 0)
			{
				return false;
			}
			bool enabledByLease = _enabledByLease;
			_enabledByLease = false;
			if (!enabledByLease)
			{
				return false;
			}
			SetSwitch(isEnabled: false);
			return true;
		}
	}

	private static void SetSwitch(bool isEnabled)
	{
		AppContext.SetSwitch("System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization", isEnabled);
	}
}
