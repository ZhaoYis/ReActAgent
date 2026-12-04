using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools;

/// <summary>
/// 持有子代理委派工具的注册表。
/// </summary>
/// <remarks>
/// <para><b>职责边界：</b>只承载"委派"与"转交"两个工具，
/// 供宿主按需并入主 Agent 的工具集合。</para>
/// <para><b>为什么独立成表：</b>子代理自身不应再拥有委派能力，
/// 否则两个代理可以互相委派，成本无界。</para>
/// </remarks>
public sealed class SubAgentToolRegistry : IToolRegistry
{
    private readonly ToolRegistry _inner = new();

    /// <summary>
    /// 向注册表登记一个工具。
    /// </summary>
    /// <param name="tool">待登记的工具。</param>
    public void Register(ITool tool) => _inner.Register(tool);

    /// <inheritdoc />
    public IReadOnlyList<ToolDefinition> Definitions => _inner.Definitions;

    /// <inheritdoc />
    public ITool Resolve(string name) => _inner.Resolve(name);

    /// <inheritdoc />
    public bool Contains(string name) => _inner.Contains(name);
}
