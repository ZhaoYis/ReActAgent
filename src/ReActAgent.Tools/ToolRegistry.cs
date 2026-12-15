using System.Text.Json;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools;

/// <summary>
/// 基于内存字典的工具注册表。
/// </summary>
public sealed class ToolRegistry : ISharedToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private IReadOnlyList<ToolDefinition>? _cachedDefinitions;

    /// <summary>
    /// 创建一个空注册表；工具随后通过 <see cref="Register"/> 逐个登记。
    /// </summary>
    public ToolRegistry()
    {
    }

    /// <summary>
    /// 使用给定的工具集合初始化注册表。
    /// </summary>
    /// <param name="tools">
    /// 候选工具集合。声明了 <see cref="IToolAvailability"/> 的工具，
    /// 仅在自身可用时才进入注册表。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="tools"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="InvalidOperationException">存在同名工具时抛出。</exception>
    public ToolRegistry(IEnumerable<ITool> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);

        foreach (var tool in tools)
        {
            if (tool is IToolAvailability availability && !availability.IsAvailable)
            {
                // 当前配置下不可用的工具不进清单：模型看不到它，也就不会调用它。
                continue;
            }

            Register(tool);
        }
    }

    /// <summary>
    /// 获取已注册的工具数量。
    /// </summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _tools.Count;
            }
        }
    }

    /// <summary>
    /// 获取当前注册的全部工具定义。
    /// </summary>
    public IReadOnlyList<ToolDefinition> Definitions
    {
        get
        {
            lock (_gate)
            {
                return _cachedDefinitions ??= BuildDefinitions();
            }
        }
    }

    /// <summary>
    /// 注册一个工具。
    /// </summary>
    /// <param name="tool">待注册的工具。</param>
    /// <exception cref="ArgumentNullException"><paramref name="tool"/> 为 <see langword="null"/> 时抛出。</exception>
    /// <exception cref="InvalidOperationException">同名工具已被注册时抛出。</exception>
    public void Register(ITool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        lock (_gate)
        {
            if (_tools.ContainsKey(tool.Name))
            {
                throw new InvalidOperationException($"工具名 '{tool.Name}' 已被注册，工具名必须全局唯一。");
            }

            _tools[tool.Name] = tool;
            _cachedDefinitions = null;
        }
    }

    /// <summary>
    /// 注册一组工具。
    /// </summary>
    /// <param name="tools">待注册的工具集合。</param>
    public void RegisterRange(IEnumerable<ITool> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);

        foreach (var tool in tools)
        {
            Register(tool);
        }
    }

    /// <summary>
    /// 判断指定名称的工具是否已注册。
    /// </summary>
    /// <param name="name">待查找的工具名。</param>
    /// <returns>已注册返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public bool Contains(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        lock (_gate)
        {
            return _tools.ContainsKey(name);
        }
    }

    /// <summary>
    /// 按名称解析工具实例。
    /// </summary>
    /// <param name="name">待解析的工具名。</param>
    /// <returns>对应的工具实例。</returns>
    /// <exception cref="ToolNotFoundException">名称未注册时抛出。</exception>
    public ITool Resolve(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw new ToolNotFoundException(name ?? string.Empty);
        }

        lock (_gate)
        {
            if (_tools.TryGetValue(name, out var tool))
            {
                return tool;
            }
        }

        throw new ToolNotFoundException(name);
    }

    private IReadOnlyList<ToolDefinition> BuildDefinitions()
    {
        var definitions = new List<ToolDefinition>(_tools.Count);

        foreach (var tool in _tools.Values.OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            definitions.Add(new ToolDefinition
            {
                Type = "function",
                Function = new ToolFunctionDefinition
                {
                    Name = tool.Name,
                    Description = tool.Description,
                    Parameters = tool.ParametersSchema.Clone(),
                },
            });
        }

        return definitions;
    }
}
