namespace ReActAgent.Tools;

/// <summary>
/// 标注一个类型为可被模型调用的工具。
/// </summary>
/// <remarks>
/// 该特性用于按程序集批量发现工具：
/// 标注的类型必须实现 <see cref="Abstractions.ITool"/> 且提供公开的无参构造函数。
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ToolAttribute : Attribute
{
    /// <summary>
    /// 获取或设置工具名称；留空时使用类型的 <c>Name</c> 属性值。
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// 获取或设置工具用途说明；留空时使用 <see cref="Abstractions.ITool.Description"/> 的值。
    /// </summary>
    public string? Description { get; set; }
}
