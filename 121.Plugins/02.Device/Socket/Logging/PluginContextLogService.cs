using System;
using System.Threading;
using Mes121.Contracts;
using Mes121.Contracts.Logging;

namespace Mes121.DevicePlugin.Logging;

internal sealed class PluginContextLogService : ILogService
{
	private IPluginContext? _context;

	public void SetContext(IPluginContext context)
	{
		ArgumentNullException.ThrowIfNull(context, "context");
		Volatile.Write(ref _context, context);
	}

	public void Info(string message)
	{
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogInfo(message);
		}
	}

	public void Info(string message, string source)
	{
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogInfo(FormatSource(message, source));
		}
	}

	public void Alarm(string message)
	{
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogInfo("[报警] " + message);
		}
	}

	public void Alarm(string message, string source)
	{
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogInfo("[报警] " + FormatSource(message, source));
		}
	}

	public void Error(string message)
	{
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogError(message);
		}
	}

	public void Error(string message, string source)
	{
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogError(FormatSource(message, source));
		}
	}

	public void Error(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception, "exception");
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogError(exception.Message, exception);
		}
	}

	public void Error(Exception exception, string source)
	{
		ArgumentNullException.ThrowIfNull(exception, "exception");
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogError(FormatSource(exception.Message, source), exception);
		}
	}

	public void Error(string message, Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception, "exception");
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogError(message, exception);
		}
	}

	public void Error(string message, Exception exception, string source)
	{
		ArgumentNullException.ThrowIfNull(exception, "exception");
		IPluginContext? context = GetContext();
		if (context != null)
		{
			context.LogError(FormatSource(message, source), exception);
		}
	}

	private IPluginContext? GetContext()
	{
		return Volatile.Read(in _context);
	}

	private static string FormatSource(string message, string source)
	{
		return string.IsNullOrWhiteSpace(source) ? message : ("[" + source + "] " + message);
	}
}
