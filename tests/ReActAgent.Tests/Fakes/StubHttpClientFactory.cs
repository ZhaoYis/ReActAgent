namespace ReActAgent.Tests.Fakes;

using System.Net.Http;

/// <summary>
/// 返回固定 HTTP 客户端的客户端工厂替身。
/// </summary>
public sealed class StubHttpClientFactory : IHttpClientFactory
{
    private readonly Func<string, HttpClient> _factory;

    /// <summary>
    /// 使用给定的客户端创建逻辑初始化工厂。
    /// </summary>
    /// <param name="factory">按客户端名创建客户端的委托。</param>
    public StubHttpClientFactory(Func<string, HttpClient> factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// 使用固定的客户端初始化工厂：任何名字都返回同一个客户端。
    /// </summary>
    /// <param name="client">要返回的客户端。</param>
    public StubHttpClientFactory(HttpClient client)
    {
        _factory = _ => client;
    }

    /// <inheritdoc/>
    public HttpClient CreateClient(string name)
    {
        return _factory(name);
    }
}
