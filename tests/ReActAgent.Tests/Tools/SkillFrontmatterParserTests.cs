using ReActAgent.Tools.Skills;

namespace ReActAgent.Tests.Tools;

/// <summary>
/// 验证技能 frontmatter 的解析行为。
/// </summary>
public sealed class SkillFrontmatterParserTests
{
    [Fact]
    public void Parse_标准格式_返回名称说明与正文()
    {
        var content = """
                      ---
                      name: browser-automation
                      description: 浏览器自动化 CLI
                      ---

                      # 浏览器自动化

                      第一步：打开页面。
                      """;

        var result = SkillFrontmatterParser.Parse(content);

        result.IsValid.Should().BeTrue();
        result.Name.Should().Be("browser-automation");
        result.Description.Should().Be("浏览器自动化 CLI");
        result.Body.Should().Contain("# 浏览器自动化");
        result.Body.Should().Contain("第一步：打开页面。");
    }

    [Fact]
    public void Parse_值带引号_去掉引号保留内容()
    {
        var content = """
                      ---
                      name: "quoted-skill"
                      description: '带引号的说明'
                      ---
                      正文
                      """;

        var result = SkillFrontmatterParser.Parse(content);

        result.IsValid.Should().BeTrue();
        result.Name.Should().Be("quoted-skill");
        result.Description.Should().Be("带引号的说明");
    }

    [Fact]
    public void Parse_多行值_按YAML语义合并为一段()
    {
        var content = """
                      ---
                      name: multi-line
                      description: >
                        第一行
                        第二行
                      ---
                      正文
                      """;

        var result = SkillFrontmatterParser.Parse(content);

        result.IsValid.Should().BeTrue();
        result.Description.Should().Contain("第一行");
        result.Description.Should().Contain("第二行");
    }

    [Fact]
    public void Parse_含未知键_被忽略且不影响解析()
    {
        var content = """
                      ---
                      name: with-extra
                      description: 带额外字段
                      allowed-tools: Bash(rg:*)
                      ---
                      正文
                      """;

        var result = SkillFrontmatterParser.Parse(content);

        result.IsValid.Should().BeTrue();
        result.Name.Should().Be("with-extra");
    }

    [Fact]
    public void Parse_缺少frontmatter_返回无效结果()
    {
        var result = SkillFrontmatterParser.Parse("# 只有正文，没有 frontmatter");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Contain("起始分隔符");
    }

    [Fact]
    public void Parse_frontmatter未闭合_返回无效结果()
    {
        var result = SkillFrontmatterParser.Parse("---\nname: x\ndescription: y\n");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Contain("结束分隔符");
    }

    [Fact]
    public void Parse_缺少name_返回无效结果()
    {
        var result = SkillFrontmatterParser.Parse("---\ndescription: 只有说明\n---\n正文");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Contain("name");
    }

    [Fact]
    public void Parse_缺少description_返回无效结果()
    {
        var result = SkillFrontmatterParser.Parse("---\nname: only-name\n---\n正文");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Contain("description");
    }

    [Fact]
    public void Parse_非法YAML_返回无效结果而不抛异常()
    {
        var result = SkillFrontmatterParser.Parse("---\nname: [未闭合\n---\n正文");

        result.IsValid.Should().BeFalse();
        result.Error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Parse_内容为空_返回无效结果()
    {
        var result = SkillFrontmatterParser.Parse(string.Empty);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Parse_文件带BOM_能正确识别起始分隔符()
    {
        var content = "﻿---\nname: bom-skill\ndescription: 带 BOM\n---\n正文";

        var result = SkillFrontmatterParser.Parse(content);

        result.IsValid.Should().BeTrue();
        result.Name.Should().Be("bom-skill");
    }

    [Fact]
    public void Parse_使用CRLF换行_能正确解析()
    {
        var content = "---\r\nname: crlf-skill\r\ndescription: CRLF 换行\r\n---\r\n正文内容";

        var result = SkillFrontmatterParser.Parse(content);

        result.IsValid.Should().BeTrue();
        result.Name.Should().Be("crlf-skill");
        result.Body.Should().Contain("正文内容");
    }

    [Fact]
    public void Parse_正文为空_仍然返回有效结果()
    {
        var result = SkillFrontmatterParser.Parse("---\nname: empty-body\ndescription: 没有正文\n---\n");

        result.IsValid.Should().BeTrue();
        result.Body.Should().BeEmpty();
    }
}
