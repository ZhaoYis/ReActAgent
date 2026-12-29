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
        var options = Options.Create(new SessionOptions
        { Storage = SessionStorageMode.Memory, StoragePath = "./.sessions-test" });
        var factory = CreateFactory(options);

        factory.Create().Should().BeOfType<InMemorySessionStore>();
    }

    [Fact]
    public void Create_文件方式_取到文件存储()
    {
        var options = Options.Create(new SessionOptions { Storage = SessionStorageMode.FileSystem, StoragePath = "./.sessions-test" });
        var factory = CreateFactory(options);

        factory.Create().Should().BeOfType<FileSystemSessionStore>();
    }

    [Fact]
    public void 存储实现_自述存储方式_与配置语义一致()
    {
        var options = Options.Create(new SessionOptions { Storage = SessionStorageMode.Memory, StoragePath = "./.sessions-test" });

        new InMemorySessionStore(options, null, null, null).Mode.Should().Be(SessionStorageMode.Memory);
    }

    [Fact]
    public void Create_没有实现声明该方式_抛出异常()
    {
        var options = Options.Create(new SessionOptions { Storage = SessionStorageMode.FileSystem, StoragePath = "./.sessions-test" });
        var factory = new SessionStoreFactory(
            [new InMemorySessionStore(options, null, null, null)], options);

        var act = () => factory.Create();

        act.Should().Throw<InvalidOperationException>().WithMessage("*FileSystem*");
    }

    [Fact]
    public void Create_候选为空_抛出异常()
    {
        var options = Options.Create(new SessionOptions { Storage = SessionStorageMode.Memory, StoragePath = "./.sessions-test" });
        var factory = new SessionStoreFactory([], options);

        var act = () => factory.Create();

        act.Should().Throw<InvalidOperationException>();
    }

    /// <summary>
    /// 构造只含内存与文件两种候选实现的工厂。
    /// </summary>
    /// <returns>会话存储工厂。</returns>
    private static SessionStoreFactory CreateFactory(IOptions<SessionOptions> options)
    {
        return new SessionStoreFactory(
        [
            new InMemorySessionStore(options, null, null, null),
            new FileSystemSessionStore(options, null, null, null),
        ], options);
    }
}
