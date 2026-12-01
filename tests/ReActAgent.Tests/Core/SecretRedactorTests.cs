using ReActAgent.Core.Observability;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证轨迹写入前的密钥脱敏行为。
/// </summary>
public sealed class SecretRedactorTests
{
    [Fact]
    public void Redact_形如密钥的片段_替换为占位文本()
    {
        var result = SecretRedactor.Redact("使用 " + FakeApiKey + " 完成");

        result.Should().NotContain(FakeApiKey);
        result.Should().Contain(SecretRedactor.Placeholder);
    }

    [Fact]
    public void Redact_形如Bearer令牌的片段_保留前缀()
    {
        var result = SecretRedactor.Redact("Authorization: Bearer abcdef1234567890");

        result.Should().NotContain("abcdef1234567890");
        result.Should().Contain("Bearer");
        result.Should().Contain(SecretRedactor.Placeholder);
    }

    [Fact]
    public void Redact_形如键值对凭据的片段_保留键名()
    {
        var result = SecretRedactor.Redact("api_key=abcdef123456");

        result.Should().NotContain("abcdef123456");
        result.Should().Contain("api_key");
        result.Should().Contain(SecretRedactor.Placeholder);
    }

    [Fact]
    public void Redact_普通文本_保持原样()
    {
        var result = SecretRedactor.Redact("读取文件 ./data.txt 成功");

        result.Should().Be("读取文件 ./data.txt 成功");
    }

    [Fact]
    public void Redact_空文本_返回空字符串()
    {
        SecretRedactor.Redact(string.Empty).Should().BeEmpty();
    }

    /// <summary>
    /// 构造一个形似密钥的测试样本。
    /// </summary>
    /// <remarks>
    /// 样本在运行时拼接，避免把形似密钥的字面量写进仓库触发密钥扫描。
    /// </remarks>
    private static string FakeApiKey => "sk-" + new string('a', 26);
}
