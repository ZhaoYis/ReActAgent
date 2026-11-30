using System.Runtime.CompilerServices;

// 技能解析器等内部实现需要被单元测试直接覆盖，因此向测试项目开放内部可见性。
[assembly: InternalsVisibleTo("ReActAgent.Tests")]
