using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Tools.Skills;

/// <summary>
/// 从文件系统目录装载技能包。
/// </summary>
/// <remarks>
/// <para><b>目录约定：</b>每个配置目录的直接子目录即为一个技能包，
/// 其中必须包含 <c>SKILL.md</c>；<c>SKILL.md</c> 之外的其它文件视为附带资源。</para>
/// <para><b>容错：</b>单个技能包有问题（缺文件、格式非法、重名）只记录告警并跳过，
/// 不影响其余技能的装载。</para>
/// <para><b>线程安全：</b>扫描在构造时完成并缓存，之后只读，可并发使用。</para>
/// <para><b>信任边界：</b>技能正文属于外部输入。此处只做长度与路径限制，
/// 不对内容做可信度判断——是否装载由使用者的配置决定。</para>
/// </remarks>
public sealed class FileSystemSkillProvider : ISkillProvider
{
    /// <summary>
    /// 技能清单文件的名称。
    /// </summary>
    public const string ManifestFileName = "SKILL.md";

    /// <summary>
    /// 技能清单文件的大小上限，超过则拒绝装载。
    /// </summary>
    private const long MaxManifestBytes = 1024 * 1024;

    /// <summary>
    /// 附带资源登记的最大递归深度。
    /// </summary>
    private const int MaxResourceDepth = 3;

    private readonly IReadOnlyList<AgentSkill> _skills;
    private readonly Dictionary<string, AgentSkill> _byName;
    private readonly ILogger _logger;

    /// <summary>
    /// 使用给定的配置扫描并装载技能。
    /// </summary>
    /// <param name="options">技能配置，提供扫描目录与各项上限。</param>
    /// <param name="logger">可选的日志记录器，用于记录被跳过的技能。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public FileSystemSkillProvider(SkillOptions options, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        var skills = new List<AgentSkill>();
        var byName = new Dictionary<string, AgentSkill>(StringComparer.OrdinalIgnoreCase);

        foreach (var directory in options.Directories)
        {
            foreach (var skill in ScanDirectory(directory, options))
            {
                if (!byName.TryAdd(skill.Name, skill))
                {
                    _logger.LogWarning(
                        "技能 '{Name}' 重复出现（来源 {Source}），已保留先出现的那一份。",
                        skill.Name,
                        skill.SourcePath);
                    continue;
                }

                skills.Add(skill);
            }
        }

        var filtered = ApplyFilters(skills, options);

        _skills = filtered;
        _byName = filtered.ToDictionary(skill => skill.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 获取当前装载的全部技能。
    /// </summary>
    /// <returns>技能清单快照；顺序与扫描顺序一致。</returns>
    public IReadOnlyList<AgentSkill> List() => _skills;

    /// <summary>
    /// 按名称查找技能。
    /// </summary>
    /// <param name="name">技能名称；按大小写不敏感匹配。</param>
    /// <returns>找到的技能；未找到时返回 <see langword="null"/>。</returns>
    public AgentSkill? Find(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return _byName.TryGetValue(name.Trim(), out var skill) ? skill : null;
    }

    /// <summary>
    /// 扫描一个目录下的全部技能包。
    /// </summary>
    /// <param name="directory">配置的扫描目录。</param>
    /// <param name="options">技能配置，提供各项上限。</param>
    /// <returns>该目录下的技能集合。</returns>
    private IEnumerable<AgentSkill> ScanDirectory(string directory, SkillOptions options)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            yield break;
        }

        string root;

        try
        {
            root = Path.GetFullPath(ExpandHome(directory));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            _logger.LogWarning("技能目录 '{Directory}' 非法，已跳过。", directory);
            yield break;
        }

        if (!Directory.Exists(root))
        {
            _logger.LogWarning("技能目录 '{Directory}' 不存在，已跳过。", directory);
            yield break;
        }

        string[] candidates;

        try
        {
            candidates = Directory.GetDirectories(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "读取技能目录 '{Directory}' 失败，已跳过。", directory);
            yield break;
        }

        foreach (var candidate in candidates.OrderBy(path => path, StringComparer.Ordinal))
        {
            var skill = LoadSkill(candidate, options);

            if (skill is not null)
            {
                yield return skill;
            }
        }
    }

    /// <summary>
    /// 装载单个技能包。
    /// </summary>
    /// <param name="directory">技能包目录。</param>
    /// <param name="options">技能配置，提供各项上限。</param>
    /// <returns>装载成功返回技能；失败返回 <see langword="null"/> 并记录告警。</returns>
    private AgentSkill? LoadSkill(string directory, SkillOptions options)
    {
        var manifest = Path.Combine(directory, ManifestFileName);

        if (!File.Exists(manifest))
        {
            return null;
        }

        // 清单本身是符号链接时直接拒绝：否则模型可以通过一个"技能"读到任意文件。
        if (PathSafety.IsSymbolicLink(manifest))
        {
            _logger.LogWarning("技能清单 '{Manifest}' 是符号链接，已跳过。", manifest);
            return null;
        }

        var info = new FileInfo(manifest);

        if (info.Length > MaxManifestBytes)
        {
            _logger.LogWarning("技能清单 '{Manifest}' 超过 {Limit} 字节，已跳过。", manifest, MaxManifestBytes);
            return null;
        }

        string content;

        try
        {
            content = File.ReadAllText(manifest);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "读取技能清单 '{Manifest}' 失败，已跳过。", manifest);
            return null;
        }

        var parsed = SkillFrontmatterParser.Parse(content);

        if (!parsed.IsValid)
        {
            _logger.LogWarning("技能清单 '{Manifest}' 解析失败，已跳过：{Error}", manifest, parsed.Error);
            return null;
        }

        var name = parsed.Name;
        var body = Truncate(parsed.Body, options.MaxBodyChars);
        var resources = CollectResources(directory, options.MaxResourcesPerSkill);

        return new AgentSkill
        {
            Name = name,
            Description = parsed.Description,
            Body = body,
            SourcePath = manifest,
            Resources = resources,
        };
    }

    /// <summary>
    /// 登记技能目录中的附带资源。
    /// </summary>
    /// <param name="directory">技能包目录。</param>
    /// <param name="maxCount">最多登记的资源数。</param>
    /// <returns>资源相对路径清单。</returns>
    /// <remarks>
    /// 只登记相对路径且不登记符号链接：绝对路径会泄露本机目录结构，
    /// 而符号链接可能指向技能目录之外的文件。
    /// </remarks>
    private IReadOnlyList<string> CollectResources(string directory, int maxCount)
    {
        if (maxCount <= 0)
        {
            return [];
        }

        var resources = new List<string>();

        try
        {
            CollectResourcesCore(directory, directory, 0, maxCount, resources);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "登记技能目录 '{Directory}' 的附带资源时失败。", directory);
        }

        return resources;
    }

    /// <summary>
    /// 递归收集资源文件。
    /// </summary>
    /// <param name="root">技能包根目录。</param>
    /// <param name="current">当前目录。</param>
    /// <param name="depth">当前递归深度。</param>
    /// <param name="maxCount">最多登记的资源数。</param>
    /// <param name="resources">已收集的资源清单。</param>
    private void CollectResourcesCore(
        string root,
        string current,
        int depth,
        int maxCount,
        List<string> resources)
    {
        if (resources.Count >= maxCount || depth > MaxResourceDepth)
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(current))
        {
            if (resources.Count >= maxCount)
            {
                return;
            }

            var name = Path.GetFileName(file);

            if (name == ManifestFileName)
            {
                continue;
            }

            // 符号链接不登记：它可能指向技能目录之外。
            if (PathSafety.IsSymbolicLink(file))
            {
                continue;
            }

            resources.Add(Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'));
        }

        foreach (var directory in Directory.EnumerateDirectories(current))
        {
            if (resources.Count >= maxCount)
            {
                return;
            }

            if (PathSafety.IsSymbolicLink(directory))
            {
                continue;
            }

            CollectResourcesCore(root, directory, depth + 1, maxCount, resources);
        }
    }

    /// <summary>
    /// 应用白名单与数量上限。
    /// </summary>
    /// <param name="skills">扫描得到的技能集合。</param>
    /// <param name="options">技能配置，提供白名单与上限。</param>
    /// <returns>过滤后的技能集合。</returns>
    private IReadOnlyList<AgentSkill> ApplyFilters(List<AgentSkill> skills, SkillOptions options)
    {
        IEnumerable<AgentSkill> result = skills;

        if (options.AllowedSkills.Count > 0)
        {
            var allowed = new HashSet<string>(options.AllowedSkills, StringComparer.OrdinalIgnoreCase);
            result = result.Where(skill => allowed.Contains(skill.Name));
        }

        var list = result.ToList();

        if (list.Count > options.MaxSkills)
        {
            _logger.LogWarning(
                "技能数量 {Count} 超过上限 {Max}，已截断。",
                list.Count,
                options.MaxSkills);

            list = list.Take(Math.Max(0, options.MaxSkills)).ToList();
        }

        return list;
    }

    /// <summary>
    /// 展开路径中的 <c>~</c> 为用户主目录。
    /// </summary>
    /// <param name="path">原始路径。</param>
    /// <returns>展开后的路径。</returns>
    private static string ExpandHome(string path)
    {
        if (path == "~")
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, path[2..]);
        }

        return path;
    }

    /// <summary>
    /// 按上限截断文本。
    /// </summary>
    /// <param name="text">原始文本。</param>
    /// <param name="maxChars">字符上限。</param>
    /// <returns>截断后的文本。</returns>
    private static string Truncate(string text, int maxChars)
    {
        if (maxChars <= 0 || text.Length <= maxChars)
        {
            return text;
        }

        return string.Concat(text.AsSpan(0, maxChars), $"...[已截断，原始长度 {text.Length} 字符]");
    }
}
