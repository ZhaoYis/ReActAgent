using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core;

/// <summary>
/// 汇总多次模型调用的 token 消耗。
/// </summary>
internal sealed class TokenUsageTotals
{
    private int _promptTokens;
    private int _completionTokens;

    public void Add(TokenUsage? usage)
    {
        if (usage is null)
        {
            return;
        }

        _promptTokens += usage.PromptTokens;
        _completionTokens += usage.CompletionTokens;
    }

    public TokenUsage Build()
    {
        return new TokenUsage
        {
            PromptTokens = _promptTokens,
            CompletionTokens = _completionTokens,
            TotalTokens = _promptTokens + _completionTokens
        };
    }
}
