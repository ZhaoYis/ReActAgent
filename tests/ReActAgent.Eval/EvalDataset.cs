using System.Text;
using System.Text.Json;

namespace ReActAgent.Eval;

/// <summary>
/// 读写 JSONL 格式的评测数据集。
/// </summary>
/// <remarks>
/// <para><b>为什么用 JSONL：</b>一行一个用例便于人工编辑与版本对比，
/// 追加用例也不需要重排整个文件。</para>
/// <para><b>失败语义：</b>文件不存在或某一行不是合法 JSON 时抛出
/// <see cref="InvalidDataException"/>，并指出出错的行号。</para>
/// <para><b>线程安全：</b>本类型不可变，静态方法无状态。</para>
/// </remarks>
public static class EvalDataset
{
    /// <summary>
    /// 数据集文件的 JSON 序列化选项。
    /// </summary>
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// 从 JSONL 文件读取用例。
    /// </summary>
    /// <param name="path">数据集文件路径。</param>
    /// <returns>读到的用例集合，按文件中的顺序排列。</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> 为空时抛出。</exception>
    /// <exception cref="FileNotFoundException">文件不存在时抛出。</exception>
    /// <exception cref="InvalidDataException">某一行不是合法 JSON 或缺少标识时抛出。</exception>
    public static IReadOnlyList<EvalCase> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"评测数据集不存在：{path}", path);
        }

        var cases = new List<EvalCase>();
        var lineNumber = 0;

        foreach (var line in File.ReadLines(path))
        {
            lineNumber++;

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            EvalCase? evalCase;

            try
            {
                evalCase = JsonSerializer.Deserialize<EvalCase>(line, SerializerOptions);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"数据集第 {lineNumber} 行不是合法 JSON：{ex.Message}", ex);
            }

            if (evalCase is null)
            {
                throw new InvalidDataException($"数据集第 {lineNumber} 行解析结果为空。");
            }

            if (string.IsNullOrWhiteSpace(evalCase.Id))
            {
                throw new InvalidDataException($"数据集第 {lineNumber} 行缺少 id。");
            }

            cases.Add(evalCase);
        }

        return cases;
    }

    /// <summary>
    /// 把用例集合写成 JSONL 文件。
    /// </summary>
    /// <param name="cases">待写出的用例集合。</param>
    /// <param name="path">目标文件路径；父目录不存在时自动创建。</param>
    /// <exception cref="ArgumentNullException"><paramref name="cases"/> 为 <see langword="null"/> 时抛出。</exception>
    public static void Save(IEnumerable<EvalCase> cases, string path)
    {
        ArgumentNullException.ThrowIfNull(cases);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var writer = new StreamWriter(path, append: false, Encoding.UTF8);

        foreach (var evalCase in cases)
        {
            writer.WriteLine(JsonSerializer.Serialize(evalCase, SerializerOptions));
        }
    }
}
