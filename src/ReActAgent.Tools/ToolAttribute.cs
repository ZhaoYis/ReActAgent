namespace ReActAgent.Tools;

/// <summary>
/// 标注一个类型为可被模型调用的工具。
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ToolAttribute : Attribute
{
}
