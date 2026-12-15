using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.BuiltIn;

namespace ReActAgent.Tools;

/// <summary>
/// 持有子代理委派工具的注册表。
/// </summary>
/// <remarks>
/// 工具集合在构造时固定：委派与转交是这套注册表的全部职责，
/// 运行期再往里加工具会让"子代理自身也能再委派"这条边界失效。
/// </remarks>
public sealed class SubAgentToolRegistry : ISubToolRegistry
{
    private readonly Dictionary<string, ITool> _tools;

    /// <summary>
    /// 使用委派与转交工具初始化注册表。
    /// </summary>
    /// <param name="delegateTool">委派工具：把任务交给子代理执行并取回结论。</param>
    /// <param name="handoffTool">转交工具：把后续对话整体交给目标代理。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public SubAgentToolRegistry(SubAgentTool delegateTool, HandoffTool handoffTool)
    {
        ArgumentNullException.ThrowIfNull(delegateTool);
        ArgumentNullException.ThrowIfNull(handoffTool);

        _tools = new Dictionary<string, ITool>(StringComparer.Ordinal)
        {
            [delegateTool.Name] = delegateTool,
            [handoffTool.Name] = handoffTool,
        };
    }

    /// <summary>
    /// 获取已注册工具的定义集合。
    /// </summary>
    /// <remarks>
    /// 定义在构造时固定，之后不再变化，因此可以安全地重复读取。
    /// </remarks>
    public IReadOnlyList<ToolDefinition> Definitions =>
    [
        .. _tools.Values
            .OrderBy(tool => tool.Name, StringComparer.Ordinal)
            .Select(tool => new ToolDefinition
            {
                Type = "function",
                Function = new ToolFunctionDefinition
                {
                    Name = tool.Name,
                    Description = tool.Description,
                    Parameters = tool.ParametersSchema.Clone(),
                },
            }),
    ];

    /// <summary>
    /// 按名字解析工具。
    /// </summary>
    /// <param name="name">工具名。</param>
    /// <returns>对应的工具实例。</returns>
    /// <exception cref="Abstractions.Exceptions.ToolNotFoundException">
    /// 名字未登记时抛出。
    /// </exception>
    public ITool Resolve(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw new ToolNotFoundException(name ?? string.Empty);
        }

        if (_tools.TryGetValue(name, out var tool))
        {
            return tool;
        }

        throw new ToolNotFoundException(name);
    }

    /// <summary>
    /// 判断是否登记了指定名字的工具。
    /// </summary>
    /// <param name="name">工具名。</param>
    /// <returns>已登记返回 <see langword="true"/>。</returns>
    public bool Contains(string name) => !string.IsNullOrEmpty(name) && _tools.ContainsKey(name);
}
