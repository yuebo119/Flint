// Flint 静态站点生成器
// 环境变量覆盖处理器

using Flint.Core.Abstractions;

namespace Flint.Core.Configuration;

/// <summary>
/// 环境变量覆盖处理器
/// 支持通过环境变量覆盖配置文件中的值
/// </summary>
/// <remarks>
/// 环境变量命名规则：
/// - 前缀: Flint_
/// - 嵌套属性使用双下划线分隔: Flint_SECURITY__HTTPTIMEOUT
/// - 属性名转换为大写: Flint_BASEURL
/// </remarks>
public static class EnvironmentOverrides
{
    /// <summary>
    /// 环境变量前缀
    /// </summary>
    public const string Prefix = "Flint_";

    /// <summary>
    /// 嵌套属性分隔符
    /// </summary>
    public const string Separator = "__";

    /// <summary>
    /// 应用环境变量覆盖到配置
    /// </summary>
    /// <param name="config">原始配置</param>
    /// <returns>应用覆盖后的新配置</returns>
    public static SiteConfig ApplyOverrides(SiteConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        // 零覆盖早退（2026-10-21 性能优化）：先用已知键逐键探测，全部为 null
        // 时跳过全量环境变量枚举——Environment.GetEnvironmentVariables() 在
        // 无 Flint_ 变量的常见场景下是纯浪费的固定开销（每次配置加载都付）
        if (!HasAnyOverride())
        {
            return config;
        }

        // 获取所有 Flint_ 开头的环境变量；键统一大写规范化，
        // 否则 Linux 上 flint_baseurl 被收集后查询 BASEURL（区分大小写）永不命中
        var envVars = Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .Where(e => e.Key is string key && key.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => ((string)e.Key)[Prefix.Length..].ToUpperInvariant())
            .ToDictionary(
                g => g.Key,
                g => g.First().Value?.ToString() ?? "");

        if (envVars.Count == 0)
        {
            return config;
        }

        return ApplyOverridesToConfig(config, envVars);
    }

    /// <summary>
    /// 是否存在任何 Flint_ 前缀的环境变量（零覆盖早退探测）。
    /// 逐键探测已知的顶层覆盖键，避免全量枚举——常见场景（无环境变量覆盖）
    /// 下一次 GetEnvironmentVariable 调用即返回
    /// </summary>
    private static bool HasAnyOverride()
    {
        // 顶层覆盖键（不含嵌套分隔符）：这些是最常用的覆盖点
        string[] knownKeys =
        [
            "Flint_BASE_URL", "Flint_BASEURL",
            "Flint_TITLE",
            "Flint_LANGUAGE_CODE", "Flint_LANGUAGECODE",
            "Flint_THEME",
            "Flint_BUILD_DRAFTS", "Flint_BUILDDRAFTS",
            "Flint_BUILD_FUTURE", "Flint_BUILDFUTURE",
            "Flint_BUILD_EXPIRED", "Flint_BUILDEXPIRED",
            "Flint_PAGINATE",
            "Flint_PAGINATE_PATH", "Flint_PAGINATEPATH",
            "Flint_CONTENT_DIR", "Flint_CONTENTDIR",
            "Flint_LAYOUT_DIR", "Flint_LAYOUTDIR",
            "Flint_ENABLE_GIT_INFO", "Flint_ENABLEGITINFO",
            "Flint_TIME_ZONE", "Flint_TIMEZONE",
            "Flint_SUMMARY_LENGTH", "Flint_SUMMARYLENGTH",
            "Flint_DISABLE_PATH_TO_LOWER", "Flint_DISABLEPATHTOOLOWER",
            "Flint_ENABLE_INLINE_SHORTCODES", "Flint_ENABLEINLINESHORTCODES",
            "Flint_DISABLE_SHORTCODES", "Flint_DISABLESHORTCODES",
            "Flint_ENGINE"
        ];

        foreach (var key in knownKeys)
        {
            if (Environment.GetEnvironmentVariable(key) is not null)
            {
                return true;
            }
        }

        // 已知键未命中时，仍可能有不常见的 Flint_ 变量（如嵌套属性）——
        // 回退到全量枚举确保不遗漏（此路径仅在确实有非常规覆盖时触发）
        return Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .Any(e => e.Key is string key && key.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 应用环境变量覆盖到配置对象
    /// </summary>
    /// <summary>
    /// FLINT_PARAMS_&lt;KEY&gt; 覆盖 site.params（README/USAGE 文档化的能力，此前文档承诺但无实现）。
    /// 键名去前缀后转小写；未覆盖时原样返回原字典（零分配）。
    /// </summary>
    private static IReadOnlyDictionary<string, object> MergeParamsOverrides(
        IReadOnlyDictionary<string, object> current,
        Dictionary<string, string> envVars)
    {
        Dictionary<string, object>? merged = null;
        foreach (var (key, value) in envVars)
        {
            if (!key.StartsWith("PARAMS_", StringComparison.Ordinal) || key.Length == "PARAMS_".Length)
            {
                continue;
            }

            merged ??= new Dictionary<string, object>(current, StringComparer.OrdinalIgnoreCase);
            merged[key["PARAMS_".Length..].ToLowerInvariant()] = value;
        }

        return merged ?? current;
    }

    private static SiteConfig ApplyOverridesToConfig(SiteConfig config, Dictionary<string, string> envVars)
    {
        // 基本属性覆盖
        var baseUrl = GetEnvValue(envVars, "BASEURL") ?? config.BaseURL;
        var title = GetEnvValue(envVars, "TITLE") ?? config.Title;
        var languageCode = GetEnvValue(envVars, "LANGUAGECODE") ?? config.LanguageCode;
        var theme = GetEnvValue(envVars, "THEME") ?? config.Theme;
        var buildDrafts = GetEnvBool(envVars, "BUILDDRAFTS") ?? config.BuildDrafts;
        var buildFuture = GetEnvBool(envVars, "BUILDFUTURE") ?? config.BuildFuture;
        var buildExpired = GetEnvBool(envVars, "BUILDEXPIRED") ?? config.BuildExpired;
        var paginate = GetEnvInt(envVars, "PAGINATE") ?? config.Paginate;
        var paginatePath = GetEnvValue(envVars, "PAGINATEPATH") ?? config.PaginatePath;
        var enableGitInfo = GetEnvBool(envVars, "ENABLEGITINFO") ?? config.EnableGitInfo;
        var summaryLength = GetEnvInt(envVars, "SUMMARYLENGTH") ?? config.SummaryLength;
        var copyright = GetEnvValue(envVars, "COPYRIGHT") ?? config.Copyright;

        // 目录配置覆盖
        var contentDir = GetEnvValue(envVars, "CONTENTDIR") ?? config.ContentDir;
        var layoutDir = GetEnvValue(envVars, "LAYOUTDIR") ?? config.LayoutDir;
        var staticDir = GetEnvValue(envVars, "STATICDIR") ?? config.StaticDir;
        var assetDir = GetEnvValue(envVars, "ASSETDIR") ?? config.AssetDir;
        var dataDir = GetEnvValue(envVars, "DATADIR") ?? config.DataDir;
        var publishDir = GetEnvValue(envVars, "PUBLISHDIR") ?? config.PublishDir;
        var archetypeDir = GetEnvValue(envVars, "ARCHETYPEDIR") ?? config.ArchetypeDir;

        // 安全配置覆盖
        var security = ApplySecurityOverrides(config.Security, envVars);

        // 缓存配置覆盖
        var caches = ApplyCacheOverrides(config.Caches, envVars);

        // TIMEZONE 此前只在零覆盖探测表里出现、从不读取（探测到却不生效）。
        // 键名保留调用方写的下划线（Flint_TIME_ZONE → "TIME_ZONE"），两种写法都收
        var timeZone = GetEnvValue(envVars, "TIME_ZONE")
            ?? GetEnvValue(envVars, "TIMEZONE")
            ?? config.TimeZone;

        return new SiteConfig
        {
            BaseURL = baseUrl,
            Title = title,
            LanguageCode = languageCode,
            Theme = theme,
            Engine = config.Engine,
            DisableShortcodes = config.DisableShortcodes,
            BuildDrafts = buildDrafts,
            BuildFuture = buildFuture,
            BuildExpired = buildExpired,
            Paginate = paginate,
            PaginatePath = paginatePath,
            EnableGitInfo = enableGitInfo,
            TimeZone = timeZone,
            SummaryLength = summaryLength,
            Copyright = copyright,
            DisablePathToLower = config.DisablePathToLower,
            DisableKinds = config.DisableKinds,
            ContentDir = contentDir,
            LayoutDir = layoutDir,
            StaticDir = staticDir,
            AssetDir = assetDir,
            DataDir = dataDir,
            PublishDir = publishDir,
            ArchetypeDir = archetypeDir,
            Permalinks = config.Permalinks,
            Taxonomies = config.Taxonomies,
            Menus = config.Menus,
            Params = MergeParamsOverrides(config.Params, envVars),
            Markup = config.Markup,
            Outputs = config.Outputs,
            Languages = config.Languages,
            Module = config.Module,
            Security = security,
            Caches = caches,
            Author = config.Author
        };
    }

    /// <summary>
    /// 应用安全配置覆盖
    /// </summary>
    private static SecurityConfig ApplySecurityOverrides(SecurityConfig config, Dictionary<string, string> envVars)
    {
        var httpTimeout = GetEnvInt(envVars, "SECURITY__HTTPTIMEOUT") ?? config.HttpTimeout;
        var allowedDomains = GetEnvList(envVars, "SECURITY__ALLOWEDDOMAINS") ?? config.AllowedDomains;
        var allowedCommands = GetEnvList(envVars, "SECURITY__ALLOWEDCOMMANDS") ?? config.AllowedCommands;

        return new SecurityConfig
        {
            HttpTimeout = httpTimeout,
            AllowedDomains = allowedDomains,
            AllowedCommands = allowedCommands
        };
    }

    /// <summary>
    /// 应用缓存配置覆盖
    /// </summary>
    private static CacheConfig ApplyCacheOverrides(CacheConfig config, Dictionary<string, string> envVars)
    {
        var enabled = GetEnvBool(envVars, "CACHES__ENABLED") ?? config.Enabled;
        var dir = GetEnvValue(envVars, "CACHES__DIR") ?? config.Dir;
        var maxSize = GetEnvInt(envVars, "CACHES__MAXSIZE") ?? config.MaxSize;

        return new CacheConfig
        {
            Enabled = enabled,
            Dir = dir,
            MaxSize = maxSize
        };
    }

    /// <summary>
    /// 获取环境变量字符串值
    /// </summary>
    private static string? GetEnvValue(Dictionary<string, string> envVars, string key)
    {
        var value = Lookup(envVars, key);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// 查环境变量：先按原键，再按"去掉下划线后相同"的键（B1.13 / D20）。
    /// 探测表与文档使用 <c>Flint_BASE_URL</c> 这类带下划线拼写，读取端按
    /// <c>BASEURL</c> 查询——原实现探测到却不生效。两种写法现在等价
    /// </summary>
    private static string? Lookup(Dictionary<string, string> envVars, string key)
    {
        if (envVars.TryGetValue(key, out var value))
        {
            return value;
        }

        var flatKey = key.Replace("_", "");
        foreach (var (k, v) in envVars)
        {
            if (string.Equals(k.Replace("_", ""), flatKey, StringComparison.OrdinalIgnoreCase))
            {
                return v;
            }
        }
        return null;
    }

    /// <summary>
    /// 获取环境变量布尔值
    /// </summary>
    private static bool? GetEnvBool(Dictionary<string, string> envVars, string key)
    {
        var value = Lookup(envVars, key);
        if (string.IsNullOrEmpty(value))
            return null;

        return value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
               value.Equals("1", StringComparison.Ordinal) ||
               value.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 获取环境变量整数值
    /// </summary>
    private static int? GetEnvInt(Dictionary<string, string> envVars, string key)
    {
        var value = Lookup(envVars, key);
        if (string.IsNullOrEmpty(value))
            return null;

        return int.TryParse(value, out var result) ? result : null;
    }

    /// <summary>
    /// 获取环境变量列表值（逗号分隔）
    /// </summary>
    private static string[]? GetEnvList(Dictionary<string, string> envVars, string key)
    {
        var value = Lookup(envVars, key);
        if (string.IsNullOrEmpty(value))
            return null;

        return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
