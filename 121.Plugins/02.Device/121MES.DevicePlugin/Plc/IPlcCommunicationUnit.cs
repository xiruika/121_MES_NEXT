namespace Mes121.DevicePlugin.Plc;

/// <summary>
/// 表示一个可配置、可停止并按端口配置顺序执行的通讯单元。
/// </summary>
public interface IPlcCommunicationUnit
{
    /// <summary>
    /// 获取用于注册和配置映射的稳定字符串键。
    /// </summary>
    /// <remarks>
    /// 该键只用于识别通讯单元类型或配置项，不参与执行顺序排序。
    /// </remarks>
    string Key { get; }

    /// <summary>
    /// 获取通讯单元名称。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 获取或设置是否允许执行。
    /// </summary>
    bool IsEnabled { get; set; }

    /// <summary>
    /// 获取通讯单元声明的地址配置，顺序与配置声明一致。
    /// </summary>
    IReadOnlyList<ComUnitAddressConfiguration> Addresses { get; }

    /// <summary>
    /// 获取当前运行状态。
    /// </summary>
    ComUnitRuntimeState State { get; }

    /// <summary>
    /// 获取最近一次操作错误；成功操作或尚未发生错误时为 null。
    /// </summary>
    ComUnitError? LastError { get; }

    /// <summary>
    /// 执行一次通讯单元读取或信号处理。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    ValueTask ExecuteAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 写回通讯单元结果。
    /// </summary>
    /// <param name="result">需要写回的结果。</param>
    /// <param name="data">需要写回的数据。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    ValueTask WriteAsync(
        string result,
        string[] data,
        CancellationToken cancellationToken);

    /// <summary>
    /// 停止通讯单元；停止后不再执行读写操作。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    ValueTask StopAsync(CancellationToken cancellationToken);
}
