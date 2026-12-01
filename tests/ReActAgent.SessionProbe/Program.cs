using System.Globalization;

namespace ReActAgent.SessionProbe;

/// <summary>
/// 跨进程锁竞争探针的入口。
/// </summary>
/// <remarks>
/// 用法：
/// <list type="bullet">
/// <item><c>ReActAgent.SessionProbe &lt;锁文件路径&gt; &lt;持有毫秒数&gt;</c>：
/// 独占打开锁文件，打印 <c>LOCKED</c>，保持指定时长后打印 <c>RELEASED</c>。</item>
/// <item><c>ReActAgent.SessionProbe --read &lt;文件路径&gt;</c>：
/// 打印该文件的内容，用于验证另一个进程写出的会话可被读取。</item>
/// </list>
/// </remarks>
internal static class Program
{
    /// <summary>
    /// 执行探针。
    /// </summary>
    /// <param name="args">模式参数。</param>
    /// <returns>进程退出码；参数错误或加锁失败时返回非零值。</returns>
    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--read")
        {
            return ReadFile(args[1]);
        }

        if (args.Length < 2)
        {
            Console.Error.WriteLine("用法：ReActAgent.SessionProbe <锁文件路径> <持有毫秒数> | --read <文件路径>");
            return 2;
        }

        var path = args[0];
        var holdMs = int.Parse(args[1], CultureInfo.InvariantCulture);

        try
        {
            using var stream = new FileStream(
                path,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);

            Console.Out.WriteLine("LOCKED");
            Console.Out.Flush();

            Thread.Sleep(holdMs);

            Console.Out.WriteLine("RELEASED");
            Console.Out.Flush();

            return 0;
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"加锁失败：{ex.Message}");
            return 3;
        }
    }

    /// <summary>
    /// 读取并打印指定文件的内容。
    /// </summary>
    /// <param name="path">文件路径。</param>
    /// <returns>进程退出码；读取失败时返回非零值。</returns>
    private static int ReadFile(string path)
    {
        try
        {
            Console.Out.Write(File.ReadAllText(path));
            Console.Out.Flush();
            return 0;
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"读取失败：{ex.Message}");
            return 4;
        }
    }
}
