using System.Runtime.CompilerServices;

// 协议映射与 SSE 解析属于内部实现，需要被单元测试直接覆盖，因此向测试项目开放内部可见性。
[assembly: InternalsVisibleTo("ReActAgent.Tests")]
