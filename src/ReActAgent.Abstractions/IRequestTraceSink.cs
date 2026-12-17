namespace ReActAgent.Abstractions;

/// <summary>
/// 抽象请求级的轨迹出口：在全局输出目标之外，还能挂载本次请求专属的输出目标。
/// </summary>
/// <remarks>
/// <para>用途：SSE 这类"本次请求才有意义"的出口（内容增量、轨迹事件）
/// 不能挂到全局输出目标上——全局目标跨请求共享，挂在上面的东西会被别的请求看到。
/// 本端口把"本次请求的额外出口"限定在请求作用域内。</para>
/// <para>挂载关系是"转发"而非"替换"：全局输出目标照常收到内容，
/// 挂载目标收到的是同一份内容的另一份投递。</para>
/// </remarks>
public interface IRequestTraceSink : ITraceSink
{
    /// <summary>
    /// 挂载本次请求的输出目标。
    /// </summary>
    /// <param name="sink">输出目标；为 <see langword="null"/> 时抛出。</param>
    /// <remarks>
    /// 同一作用域内只保留一个挂载目标：后挂载的替换先挂载的。
    /// </remarks>
    void Attach(ITraceSink sink);

    /// <summary>
    /// 卸载当前挂载的输出目标。
    /// </summary>
    /// <remarks>
    /// 没有挂载目标时调用是安全的空操作。
    /// </remarks>
    void Detach();
}
