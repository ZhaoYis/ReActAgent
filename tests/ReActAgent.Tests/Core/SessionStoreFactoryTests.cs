namespace ReActAgent.Tests.Core;

using ReActAgent.Core.Sessions;

/// <summary>
/// 验证会话存储工厂按存储方式挑选候选实现的行为。
/// </summary>
public sealed class SessionStoreFactoryTests
{
    [Fact]
    public void Create_内存方式_取到内存存储()
    {
        var factory = CreateFactory();

        factory.Create(SessionStorageMode.Memory).Should().BeOfType<InMemorySessionStore>();
    }

    [Fact]
    public void Create_文件方式_取到文件存储()
    {
        var factory = CreateFactory();

        factory.Create(SessionStorageMode.FileSystem).Should().BeOfType<FileSystemSessionStore>();
    }

    [Fact]
    public void 存储实现_自述存储方式_与配置语义一致()
    {
        var options = Options.Create(new SessionOptions { StoragePath = "./.sessions-test" });

        new InMemorySessionStore(options).Mode.Should().Be(SessionStorageMode.Memory);
        new FileSystemSessionStore(options).Mode.Should().Be(SessionStorageMode.FileSystem);
    }

    [Fact]
    public void Create_没有实现声明该方式_抛出异常()
    {
        var factory = new SessionStoreFactory(
            [new InMemorySessionStore(Options.Create(new SessionOptions()))],
            Options.Create(new SessionOptions()),
            new ModelMessageSummarizer(new ScriptedChatModel(), Options.Create(new SessionOptions())));

        var act = () => factory.Create(SessionStorageMode.FileSystem);

        act.Should().Throw<InvalidOperationException>().WithMessage("*FileSystem*");
    }

    [Fact]
    public void Create_候选为空_抛出异常()
    {
        var factory = new SessionStoreFactory([], Options.Create(new SessionOptions()),
            new ModelMessageSummarizer(new ScriptedChatModel(), Options.Create(new SessionOptions())));

        var act = () => factory.Create(SessionStorageMode.Memory);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Create_未开启摘要_直接给出候选实现()
    {
        var factory = CreateFactory();

        factory.Create(SessionStorageMode.Memory).Should().NotBeOfType<SummarizingSessionStore>();
    }

    /// <summary>
    /// 构造只含内存与文件两种候选实现的工厂。
    /// </summary>
    /// <returns>会话存储工厂。</returns>
    private static SessionStoreFactory CreateFactory()
    {
        var options = Options.Create(new SessionOptions { StoragePath = "./.sessions-test" });

        return new SessionStoreFactory(
            [
                new InMemorySessionStore(options),
                new FileSystemSessionStore(options),
            ],
            options,
            new ModelMessageSummarizer(new ScriptedChatModel(), Options.Create(new SessionOptions())));
    }
}
