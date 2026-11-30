using System.Runtime.CompilerServices;

// 演示宿主中的纯逻辑需要被单元测试覆盖，因此向测试项目开放内部可见性。
[assembly: InternalsVisibleTo("ReActAgent.Tests")]
