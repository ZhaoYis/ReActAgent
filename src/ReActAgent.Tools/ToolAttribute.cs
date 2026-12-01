namespace ReActAgent.Tools;

/// <summary>
/// 标注一个类型为可被模型调用的工具。
/// </summary>
/// <remarks>
/// <para>该特性是纯粹的标记：它只声明“这个类型是一个工具”，
/// 不携带名称与说明——那两项以 <see cref="Abstractions.ITool"/> 的实现为准，
/// 避免同一个信息出现两个来源而互相不一致。</para>
/// <para>被标注的类型必须实现 <see cref="Abstractions.ITool"/> 且提供公开的无参构造函数，
/// 否则无法被 <see cref="ToolDiscovery"/> 按程序集发现。</para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ToolAttribute : Attribute
{
}
