using System.IO;
using System.Security.Cryptography;
using Xunit;

namespace Mes121.Tests;

public sealed class SocketDependencyTests
{
    [Fact]
    public async Task MYSocketDependency_HasExpectedSha256()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "MYSocket.dll");
        Assert.True(File.Exists(path), $"缺少 Socket 依赖：{path}");

        await using var stream = File.OpenRead(path);
        var actualHash = await SHA256.HashDataAsync(stream);

        Assert.Equal(
            "2D62CC53797F7A226058C5CF56C29BC8B5129045285ED779A73AB11BA5D33B55",
            Convert.ToHexString(actualHash));
    }
}
