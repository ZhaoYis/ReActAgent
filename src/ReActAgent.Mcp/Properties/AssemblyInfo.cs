using System.Runtime.CompilerServices;

// MCP 的传输实现需要被单元测试直接覆盖，因此向测试项目开放内部可见性。
[assembly: InternalsVisibleTo("ReActAgent.Tests")]
