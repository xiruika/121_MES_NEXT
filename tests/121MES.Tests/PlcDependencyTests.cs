using System.IO;
using System.Security.Cryptography;
using Xunit;

namespace Mes121.Tests;

public sealed class PlcDependencyTests
{
    [Theory]
    [InlineData(
        "PLC.dll",
        "1F8F4F2B7E065276B881FF5FE87377D6EAEF2259F9AB594FA176C1A6D48C6154")]
    [InlineData(
        "TwinCAT.Ads.dll",
        "48F7C256656A0E05300BFF97A8BC7714F32D332CDFC3E696A61603C98342A85C")]
    [InlineData(
        "TcAdsDll.dll",
        "39B38AC175B0127D7A3F75602A169365967F461022A32B336E5B9AE0F68B72D5")]
    public async Task LegacyPlcDependency_HasExpectedSha256(
        string fileName,
        string expectedHash)
    {
        var path = Path.Combine(AppContext.BaseDirectory, fileName);
        Assert.True(File.Exists(path), $"缺少 PLC 依赖：{path}");

        await using var stream = File.OpenRead(path);
        var actualHash = await SHA256.HashDataAsync(stream);

        Assert.Equal(
            expectedHash,
            Convert.ToHexString(actualHash));
    }
}
