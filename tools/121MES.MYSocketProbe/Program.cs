using System.Reflection;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: probe <MYSocket.dll> [--enable-binary-formatter]");
    return 2;
}

var assemblyPath = Path.GetFullPath(args[0]);
var enableBinaryFormatter = args
    .Skip(1)
    .Any(argument => string.Equals(
        argument,
        "--enable-binary-formatter",
        StringComparison.Ordinal));

if (enableBinaryFormatter)
{
    AppContext.SetSwitch(
        "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization",
        isEnabled: true);
}

Console.WriteLine($"Runtime: {Environment.Version}");
Console.WriteLine($"BinaryFormatter switch: {enableBinaryFormatter}");

var assembly = Assembly.LoadFrom(assemblyPath);
var transferType = assembly.GetType(
    "MYSocket.SocketTransferDataKit",
    throwOnError: true)!;
var instance = Activator.CreateInstance(transferType)!;
transferType.GetField("DeviceID")!.SetValue(instance, 1);

var dataConvertType = assembly.GetType(
    "MYSocket.DataConvert",
    throwOnError: true)!;
var convertMethod = dataConvertType
    .GetMethod("ConvertToBinary", BindingFlags.Public | BindingFlags.Static)!
    .MakeGenericMethod(transferType);

try
{
    var bytes = (byte[])convertMethod.Invoke(null, [instance])!;
    Console.WriteLine($"Serialization succeeded: {bytes.Length} bytes");

    var classMethod = dataConvertType
        .GetMethod("ConvertToClass", BindingFlags.Public | BindingFlags.Static)!
        .MakeGenericMethod(transferType);
    var roundTrip = classMethod.Invoke(null, [instance, bytes])!;
    var deviceId = (int)transferType.GetField("DeviceID")!.GetValue(roundTrip)!;
    Console.WriteLine($"Round-trip DeviceID: {deviceId}");
    return 0;
}
catch (TargetInvocationException exception)
{
    var inner = exception.InnerException ?? exception;
    Console.Error.WriteLine(
        $"Serialization failed: {inner.GetType().FullName}: {inner.Message}");
    return 1;
}
