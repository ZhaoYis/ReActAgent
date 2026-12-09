using ReActAgent.Core.Reasoning;

namespace ReActAgent.Core;

/// <summary>
/// 配置 ReAct 循环的运行参数。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>Agent</c> 段。所有参数均可通过配置覆盖，
/// 代码内默认值面向"稳定、低成本、不产生副作用"的通用场景。
/// </remarks>
public sealed class AgentOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Agent";

    /// <summary>
    /// 获取或设置 ReAct 的推理模式。
    /// </summary>
    /// <remarks>
    /// <see cref="ReActMode.Auto"/> 会依据模型提供方是否支持原生工具调用自动选择。
    /// </remarks>
    public ReActMode Mode { get; set; } = ReActMode.NativeToolCall;

    /// <summary>
    /// 获取或设置单次任务允许的最大迭代轮数。
    /// </summary>
    /// <remarks>
    /// 达到上限仍未产出最终答案时会抛出
    /// <see cref="Abstractions.Exceptions.MaxIterationsExceededException"/>。
    /// </remarks>
    public int MaxIterations { get; set; } = 12;

    /// <summary>
    /// 获取或设置单次模型调用失败后的最大重试次数。
    /// </summary>
    /// <remarks>
    /// 仅对可重试故障（限流、服务端错误）生效；协议错误不重试。
    /// </remarks>
    public int MaxModelRetries { get; set; } = 2;

    /// <summary>
    /// 获取或设置重试的基准延迟；实际延迟按指数增长并叠加抖动。
    /// </summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// 获取或设置采样温度；<see langword="null"/> 表示沿用模型服务端默认值。
    /// </summary>
    public double? Temperature { get; set; }

    /// <summary>
    /// 获取或设置单次回复的最大 token 数。
    /// </summary>
    public int? MaxTokens { get; set; }

    /// <summary>
    /// 获取或设置是否以流式方式调用模型。
    /// </summary>
    /// <remarks>
    /// 流式下工具参数需要跨分片聚合，因此只有在参数完整后才会执行工具。
    /// </remarks>
    public bool Stream { get; set; } = true;

    /// <summary>
    /// 获取或设置是否并行执行同一轮中的多个工具调用。
    /// </summary>
    /// <remarks>
    /// 并行执行能显著降低延迟，但要求工具之间彼此无副作用依赖。
    /// </remarks>
    public bool ParallelToolCalls { get; set; } = true;

    /// <summary>
    /// 获取或设置连续工具错误达到多少次后终止循环。
    /// </summary>
    /// <remarks>
    /// 该阈值用于防止模型在同一个失败工具上反复重试而空耗预算。
    /// </remarks>
    public int MaxConsecutiveErrors { get; set; } = 3;

    /// <summary>
    /// 获取或设置单次工具调用的超时时间。
    /// </summary>
    public TimeSpan ToolTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 获取或设置单次工具输出回喂给模型的最大字符数，超出部分会被截断。
    /// </summary>
    /// <remarks>
    /// 截断同时作用于回喂模型的观测与写入轨迹的记录：
    /// 两者用的是同一份内容，不截断会迅速耗尽上下文窗口，
    /// 也会把超长内容写进轨迹文件。
    /// </remarks>
    public int MaxToolOutputChars { get; set; } = 4000;

    /// <summary>
    /// 获取或设置本 Agent 的执行体名称。
    /// </summary>
    /// <remarks>
    /// <para>用于在轨迹里区分“这条记录是谁产生的”：多代理场景下，
    /// 主代理与子代理的记录进入同一条流，没有名字就无法归属。</para>
    /// <para>留空表示不命名：主代理默认如此，既有轨迹文件的形态因此不变。
    /// 子代理通常取自己的注册名。</para>
    /// </remarks>
    public string? AgentName { get; set; }

    /// <summary>
    /// 获取或设置自定义系统提示词。
    /// </summary>
    /// <remarks>
    /// 留空时使用 <c>ReActPromptBuilder</c> 生成的默认提示词。
    /// </remarks>
    public string? SystemPrompt { get; set; }

    /// <summary>
    /// 获取或设置是否启用会话记忆。
    /// </summary>
    public bool EnableSessionMemory { get; set; } = true;

    /// <summary>
    /// 获取或设置单次请求允许携带的最大上下文字符数。
    /// </summary>
    /// <remarks>
    /// <para>超限时按“回合”为单位丢弃最早的历史：系统提示词与当前这一轮始终保留。</para>
    /// <para>必须按回合丢弃——单独丢掉工具调用请求或工具结果会让消息序列违反协议。
    /// 小于等于 0 表示不裁剪。</para>
    /// </remarks>
    public int MaxContextChars { get; set; }

    /// <summary>
    /// 获取或设置单次请求允许携带的最大上下文 token 数。
    /// </summary>
    /// <remarks>
    /// <para>token 预算比字符预算更贴近服务端的真实限制：英文约 4 字符折 1 token，
    /// 中文约 1 字折 0.6–1 token，按字符设预算会在中文场景高估安全边际。</para>
    /// <para>与 <see cref="MaxContextChars"/> 同时配置时两条预算都生效，
    /// 裁剪后的消息同时满足两个上限。小于等于 0 表示不按 token 裁剪。</para>
    /// <para>预算只作用于可裁剪的历史：系统提示词与当前回合始终保留，
    /// 因此请求的实际 token 数可能略高于预算（与字符预算同一语义）。</para>
    /// </remarks>
    public int MaxContextTokens { get; set; }

    /// <summary>
    /// 获取或设置禁止出现在用户输入中的关键词清单。
    /// </summary>
    /// <remarks>
    /// <para>命中任意一个关键词即拒绝本次任务，模型不会被调用。
    /// 该清单只做关键词匹配，不做语义理解。</para>
    /// <para>默认为空，表示不启用输入侧拦截。</para>
    /// </remarks>
    public IReadOnlyList<string> BlockedInputKeywords { get; set; } = [];

    /// <summary>
    /// 获取或设置是否启用"先计划再执行"的推理方式。
    /// </summary>
    /// <remarks>
    /// <para>默认关闭。开启后模型会先写出编号计划，再逐步执行；
    /// 计划会多花一次输出，但复杂任务的动作更收敛。</para>
    /// <para>本开关只影响推理策略，不改变工具与终止条件。</para>
    /// </remarks>
    public bool EnablePlanning { get; set; }

    /// <summary>
    /// 获取或设置是否启用最终答案的自我检查。
    /// </summary>
    /// <remarks>
    /// <para>默认关闭。开启后模型给出答案时会先做一次自检，
    /// 有问题时采用改进后的答案。</para>
    /// <para>代价是每次收敛多一次模型调用。</para>
    /// </remarks>
    public bool EnableReflection { get; set; }

    /// <summary>
    /// 获取或设置最终答案允许的最大字符数。
    /// </summary>
    /// <remarks>
    /// 超出上限时任务以护栏拒绝结束，不会返回被截断的答案。
    /// 小于等于 0 表示不限制。
    /// </remarks>
    public int MaxOutputChars { get; set; }

    /// <summary>
    /// 获取或设置要求模型按结构化格式回复的格式类型。
    /// </summary>
    /// <remarks>
    /// <para>取值 <c>json_object</c> 或 <c>json_schema</c>；
    /// 留空表示不施加格式约束，行为与未开启该能力时一致。</para>
    /// <para>各厂商对该参数的实现并不一致：仅支持 <c>json_object</c> 的服务商
    /// 收到 <c>json_schema</c> 会直接报错，因此该开关应按服务商逐个开启。</para>
    /// </remarks>
    public string? ResponseFormatType { get; set; }

    /// <summary>
    /// 获取或设置结构化输出所用的 JSON Schema 文本。
    /// </summary>
    /// <remarks>
    /// 仅在 <see cref="ResponseFormatType"/> 为 <c>json_schema</c> 时生效；
    /// 文本不是合法 JSON 时该格式约束会被忽略（并在日志中告警）。
    /// </remarks>
    public string? ResponseFormatSchema { get; set; }

    /// <summary>
    /// 获取或设置单次任务允许的最长执行时间。
    /// </summary>
    /// <remarks>
    /// <see cref="TimeSpan.Zero"/> 表示不限制。
    /// </remarks>
    public TimeSpan TaskTimeout { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// 复制一份运行参数。
    /// </summary>
    /// <returns>逐字段复制的副本。</returns>
    /// <remarks>
    /// <para>用于“派生一份配置再改几个字段”的场景：例如子代理继承主 Agent 的全部参数，
    /// 只单独覆盖系统提示词。</para>
    /// <para>逐字段复制而不是共享引用：否则派生方改动集合会影响原件。
    /// 这一点很重要——手抄字段的写法每加一个字段就会漏一个，
    /// 新增项静默不生效比报错更难发现。</para>
    /// </remarks>
    public AgentOptions Clone() => new()
    {
        Mode = Mode,
        MaxIterations = MaxIterations,
        MaxModelRetries = MaxModelRetries,
        RetryBaseDelay = RetryBaseDelay,
        Temperature = Temperature,
        MaxTokens = MaxTokens,
        Stream = Stream,
        ParallelToolCalls = ParallelToolCalls,
        MaxConsecutiveErrors = MaxConsecutiveErrors,
        ToolTimeout = ToolTimeout,
        MaxToolOutputChars = MaxToolOutputChars,
        AgentName = AgentName,
        SystemPrompt = SystemPrompt,
        EnableSessionMemory = EnableSessionMemory,
        MaxContextChars = MaxContextChars,
        MaxContextTokens = MaxContextTokens,
        BlockedInputKeywords = [.. BlockedInputKeywords],
        EnablePlanning = EnablePlanning,
        EnableReflection = EnableReflection,
        MaxOutputChars = MaxOutputChars,
        ResponseFormatType = ResponseFormatType,
        ResponseFormatSchema = ResponseFormatSchema,
        TaskTimeout = TaskTimeout,
    };
}
