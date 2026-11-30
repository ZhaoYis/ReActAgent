namespace ReActAgent.Abstractions.Models;

/// <summary>
/// 标识 ReAct 轨迹中一个步骤所处的阶段。
/// </summary>
public enum AgentStepPhase
{
    /// <summary>
    /// 未知阶段，作为枚举的占位值。
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 推理阶段：模型产出思考过程或决定下一步行动。
    /// </summary>
    Reasoning = 1,

    /// <summary>
    /// 行动阶段：模型请求调用一个或多个工具。
    /// </summary>
    Action = 2,

    /// <summary>
    /// 观测阶段：工具执行结果回填给模型。
    /// </summary>
    Observation = 3,

    /// <summary>
    /// 收尾阶段：模型给出最终答案，循环终止。
    /// </summary>
    FinalAnswer = 4,

    /// <summary>
    /// 错误阶段：某一步发生了可恢复的错误并被降级处理。
    /// </summary>
    Error = 5,
}
