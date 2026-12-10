// Flint 静态站点生成器
// SiteBuilder 渲染调度聚合：短代码注册、依赖注册、站点上下文、页面/首页/分类页渲染

using System.Collections.Concurrent;
using Flint.Core.Abstractions;
using Flint.Core.Configuration;
using Flint.Core.Content.Shortcodes;
using Flint.Core.Models;
using Flint.Core.Templates;

namespace Flint.Core.Site;

/// <summary>
/// 站点构建器（partial）：渲染调度聚合
/// </summary>
public sealed partial class SiteBuilder
{
    /// <summary>分类页确定性序号段基（E7）：与主渲染序（renderTargets × 8）隔离</summary>
    private const int TaxonomySequenceBase = 1_000_000_000;

    /// <summary>
    /// 注册短代码：主题 layouts/shortcodes 先注册（低优先），站点后注册覆盖同名——
    /// 对齐 Hugo 主题语义（站点覆盖主题）。模板语法错误 fail-fast。
    /// 分发经 IShortcodeRenderer 接口（FLUID-MIGRATION-PLAN P5-1：SiteBuilder
    /// 不认识具体引擎，.html/.liquid 分发收敛在 router）
    /// </summary>
    private void RegisterSiteShortcodes(string sourcePath, SiteConfig config)
    {
        // P5-3：站点级关闭短代码（disableShortcodes = true 时连内置 C# 短代码
        // 也不注册——内容管线完全不经短代码，Fluid 主力站点的零 Scriban 形态）
        if (config.DisableShortcodes)
        {
            return;
        }

        if (_templateRenderer is not IShortcodeRenderer shortcodeRenderer)
        {
            return;
        }

        var layoutDirName = string.IsNullOrEmpty(config.LayoutDir) ? "layouts" : config.LayoutDir;

        // 主题列表前面的优先：反序注册，前面的主题后注册覆盖后面的
        foreach (var themeName in config.ThemeNames.Reverse())
        {
            var themeLayout = Path.Combine(sourcePath, "themes", themeName, layoutDirName);
            // shortcodes/ 与 _shortcodes/ 双形态（后者为 Hugo v0.146+ 新目录约定）
            shortcodeRenderer.RegisterShortcodesFrom(
                _contentParser.ShortcodeProcessor.Registry,
                Path.Combine(themeLayout, "_shortcodes"), themeName, isSite: false);
            shortcodeRenderer.RegisterShortcodesFrom(
                _contentParser.ShortcodeProcessor.Registry,
                Path.Combine(themeLayout, "shortcodes"), themeName, isSite: false);
        }

        var siteLayout = Path.Combine(sourcePath, layoutDirName);
        shortcodeRenderer.RegisterShortcodesFrom(
            _contentParser.ShortcodeProcessor.Registry,
            Path.Combine(siteLayout, "_shortcodes"), "站点", isSite: true);
        shortcodeRenderer.RegisterShortcodesFrom(
            _contentParser.ShortcodeProcessor.Registry,
            Path.Combine(siteLayout, "shortcodes"), "站点", isSite: true);
    }

    /// <summary>
    /// 由页面上下文构造模板查找查询（A 组）：kind 来自树节点类型，
    /// layout/type/section 参与候选级排序。layout 是"优先提示而非强制"——
    /// 候选链把 {type}/{layout}、{section}/{layout}、{layout} 置于默认名之前，
    /// 声明了但物理缺失时自然回退默认名（对齐 Hugo，且不再需要预先 TemplateExists 探测）。
    /// </summary>
    private static PageTemplateQuery BuildPageTemplateQuery(PageContext page) =>
        new()
        {
            Kind = string.IsNullOrEmpty(page.Kind) ? "page" : page.Kind,
            Layout = page.Layout,
            DeclaredType = page.DeclaredType,
            Section = page.Section,
            Taxonomy = page.TaxonomyName
        };

    private static bool IsHtmlFormat(string? formatName) =>
        string.IsNullOrEmpty(formatName) ||
        formatName.Equals("html", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 渲染期依赖注册（T4.1）：用本次渲染实际 include 的模板物理路径
    /// 覆盖静态闭包注册（条件 include 只记实际走的分支，精确化反查）。
    /// data:site.* 键不是文件路径，不进依赖图（页面集合失效由树重算覆盖），
    /// 保留在 RenderedDependencies 供后续值缓存分层消费
    /// </summary>
    private void RegisterRenderedDependencies(TemplateContext context)
    {
        // T4.3：渲染期精确登记服务对象是 watch 模式的依赖反查；一次性构建
        // （EnableDependencyTracking=false）每页跳过 N 次 File.Exists stat
        if (!_dependencyTracking ||
            context.RenderedDependencies is not { } deps ||
            string.IsNullOrEmpty(context.Page.SourcePath))
        {
            return;
        }

        // #10 零 IO 判定：依赖全部来自模板加载路径（构建内文件集不变，
        // TemplateLookup 描述符快照判定成立）；miss 时回退 File.Exists 兜住
        // 构建开始后新增的模板（与原实现行为一致，仅罕见路径付 stat）。
        // router 模式下经 ScribanRenderer 属性穿透（2026-10-19 回归修复：
        // `as ScribanTemplateRenderer` 对 router 恒 null，零 IO 优化整体失效）。
        // **仅已构造时用**（P2-4）：纯 Fluid 站点不因依赖判定触发 Scriban
        // 懒构造——未构造时走 File.Exists 回退（正确，仅罕见路径付 stat）
        var scribanRenderer = _templateRenderer switch
        {
            ScribanTemplateRenderer direct => direct,
            TemplateEngineRouter { IsScribanConstructed: true } router => router.ScribanRenderer,
            _ => null
        };
        var physicalPaths = new List<string>();
        foreach (var dep in deps)
        {
            var full = Path.GetFullPath(dep);
            if ((scribanRenderer is not null &&
                 scribanRenderer.SharedLookup.IsKnownTemplatePath(full)) ||
                File.Exists(full))
            {
                physicalPaths.Add(full);
            }
        }

        if (physicalPaths.Count > 0)
        {
            _dependencyGraph.RegisterDependency(context.Page.SourcePath, physicalPaths);
        }
    }

    private void RegisterTemplateDependencies(
        List<PageContext> pages,
        SiteConfig config,
        string sourcePath)
    {
        var layoutsDir = Path.Combine(sourcePath, string.IsNullOrEmpty(config.LayoutDir) ? "layouts" : config.LayoutDir);

        // 模板闭包只按模板名区分（T4.4）：先按名展开一次物理路径表，
        // 再广播到同模板页面（原每页 GetDependencies + GetFullPath 一套小分配）
        var closureByTemplate = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        List<string> ClosureFor(string templateName)
        {
            if (closureByTemplate.TryGetValue(templateName, out var cached))
            {
                return cached;
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { templateName };
            foreach (var dep in _templateRenderer.GetDependencies(templateName))
            {
                names.Add(dep);
            }

            var physical = names
                .Select(name => ResolveClosurePath(layoutsDir, name))
                .ToList();
            closureByTemplate[templateName] = physical;
            return physical;
        }

        foreach (var page in pages)
        {
            if (string.IsNullOrEmpty(page.SourcePath))
            {
                continue;
            }

            _dependencyGraph.RegisterDependency(page.SourcePath, ClosureFor(page.Layout ?? "single"));
        }
    }

    /// <summary>
    /// 静态闭包的物理路径解析：两侧引擎的 GetDependencies 都返回**无扩展名**
    /// 逻辑名（include 名原样，Scriban 与 Fluid 同口径）——原实现无条件补
    /// ".html"，对 Fluid 站点造出 layouts/partials/x.html 幻影路径（2026-10-22
    /// 修复）。现按盘上实际文件解析：.liquid 优先（新站点主力形态），
    /// 均不存在回落 .html（与历史行为一致）。精确依赖仍以渲染期
    /// RenderedDependencies 为准，本解析只是静态兜底。
    /// internal 供测试直测（FluidAuditFix2026Tests 锁定三形态）
    /// </summary>
    internal static string ResolveClosurePath(string layoutsDir, string name)
    {
        if (name.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".liquid", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetFullPath(Path.Combine(layoutsDir, name));
        }

        var liquid = Path.GetFullPath(Path.Combine(layoutsDir, name + ".liquid"));
        return File.Exists(liquid)
            ? liquid
            : Path.GetFullPath(Path.Combine(layoutsDir, name + ".html"));
    }

    /// <summary>
    /// 加载 data/ 目录数据（site.data 模板变量的来源）；
    /// 主题 data/ 先加载（低优先），站点后加载覆盖同名键；
    /// 目录不存在时返回空字典
    /// </summary>
    // ---- B6.1/B6.3：data 与 i18n 的构建级快照 ----
    /// <summary>data 目录快照（指纹 = 全部文件 path/mtime/size 的 FNV-64 聚合）</summary>
    private (string Fingerprint, IReadOnlyDictionary<string, object> Data)? _siteDataCache;

    /// <summary>i18n 表快照（按语言码；serve 长驻下内容保存事件复用）</summary>
    private readonly Dictionary<string, (string Fingerprint, IReadOnlyDictionary<string, string> Table)>
        _translationsCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 目录集合指纹（B6.1/B6.3）：roots 下全部文件的 (相对路径, mtime, size) 排序后
    /// FNV-64。目录不存在按空集参与——空目录的指纹稳定，不触发无谓重载
    /// </summary>
    private static string ComputeDirectoryFingerprint(List<string> roots)
    {
        var parts = new List<string>();
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root))
            {
                continue;
            }
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var info = new FileInfo(file);
                parts.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{Path.GetRelativePath(root, file)}|{info.LastWriteTimeUtc.Ticks}|{info.Length}"));
            }
        }
        parts.Sort(StringComparer.Ordinal);

        const ulong prime = 1099511628211UL;
        var hash = 14695981039346656037UL;
        foreach (var part in parts)
        {
            foreach (var c in part)
            {
                hash = (hash ^ c) * prime;
            }
        }
        return hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>data 目录集合（主题 data + 站点 data）</summary>
    private static List<string> SiteDataRoots(
        string sourcePath, IReadOnlyList<string> themeNames, SiteConfig config)
    {
        var roots = new List<string>();
        foreach (var themeName in themeNames.Reverse())
        {
            roots.Add(Path.Combine(sourcePath, "themes", themeName, "data"));
        }
        roots.Add(Path.Combine(sourcePath,
            string.IsNullOrEmpty(config.DataDir) ? "data" : config.DataDir));
        return roots;
    }

    /// <summary>
    /// i18n 表加载（B6.3 快照）：站点与主题 i18n 目录的文件指纹未变时复用上轮结果。
    /// CLI 单次构建无收益，serve 长驻下内容保存事件不再重解析翻译表
    /// </summary>
    private IReadOnlyDictionary<string, string> LoadCachedTranslations(
        string sourcePath, IReadOnlyList<string>? themeNames, string? language)
    {
        var key = language ?? "";
        var roots = new List<string>();
        if (themeNames is not null)
        {
            foreach (var themeName in themeNames.Reverse())
            {
                roots.Add(Path.Combine(sourcePath, "themes", themeName, "i18n"));
            }
        }
        roots.Add(Path.Combine(sourcePath, "i18n"));
        var fingerprint = key + "|" + ComputeDirectoryFingerprint(roots);

        if (_translationsCache.TryGetValue(key, out var cached) && cached.Fingerprint == fingerprint)
        {
            return cached.Table;
        }

        var table = Translations.Load(sourcePath, themeNames, language);
        _translationsCache[key] = (fingerprint, table);
        return table;
    }

    private async Task<IReadOnlyDictionary<string, object>> LoadSiteDataAsync(
        BuildOptions options,
        IReadOnlyList<string> themeNames,
        SiteConfig config,
        CancellationToken cancellationToken)
    {
        var roots = SiteDataRoots(options.SourcePath, themeNames, config);
        var fingerprint = ComputeDirectoryFingerprint(roots);
        if (_siteDataCache is { } cached && cached.Fingerprint == fingerprint)
        {
            return cached.Data;
        }

        var merged = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        foreach (var themeName in themeNames.Reverse())
        {
            var themeDataDir = Path.Combine(options.SourcePath, "themes", themeName, "data");
            if (Directory.Exists(themeDataDir))
            {
                foreach (var (key, value) in await _dataLoader.LoadAsync(themeDataDir, cancellationToken))
                {
                    merged[key] = value;
                }
            }
        }

        // dataDir 由配置驱动（config.dataDir），空值取 Hugo 默认名 "data"
        var dataDir = Path.Combine(options.SourcePath,
            string.IsNullOrEmpty(config.DataDir) ? "data" : config.DataDir);
        if (Directory.Exists(dataDir))
        {
            foreach (var (key, value) in await _dataLoader.LoadAsync(dataDir, cancellationToken))
            {
                merged[key] = value;
            }
        }

        // B6.1：本轮回读的结果记入快照（下一轮指纹一致时零重读）
        _siteDataCache = (fingerprint, merged);
        return merged;
    }

    private SiteContext BuildSiteContext(
        SiteConfig config,
        List<PageContext> pages,
        TaxonomyCollection taxonomies,
        IReadOnlyDictionary<string, object>? siteData = null,
        IReadOnlyDictionary<string, string>? translations = null,
        string? taxonomySignature = null,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? translationsByLanguage = null)
    {
        // 分类/词条查找注册表：词条页在第 9 阶段才渲染，而列表模板（loveit 的
        // summary 按 "/categories/xxx" 查词条页拿链接）在第 8 阶段执行。用
        // TaxonomyService 已建好的分类数据预建最小投影（与 BuildTermPages 同口径），
        // 供 GetPage 页面列表未命中时回退
        //
        // #12 投影复用：条目只依赖 taxName/term 名/slug/词条最大日期，全部在
        // taxonomy 签名覆盖内（term.Pages 恒非空 → DateTimeOffset.Now 兜底不可达）。
        // 缓存键额外纳入 BaseURL 与 taxonomy 声明键集——两者变化都走全量重建，
        // 但签名不含它们，缺了会误命中旧配置的投影
        string? lookupCacheKey = null;
        if (taxonomySignature is not null && taxonomies.Taxonomies.Count > 0)
        {
            lookupCacheKey = string.Join("\u0001",
                config.BaseURL,
                taxonomySignature,
                string.Join(",", taxonomies.Taxonomies.Keys.OrderBy(k => k, StringComparer.Ordinal)));
        }

        var lookup = new List<PageContext>();
        if (lookupCacheKey is not null &&
            _lookupProjectionCache.TryGetValue(lookupCacheKey, out var cachedLookup) &&
            cachedLookup.Count > 0)
        {
            lookup = cachedLookup;
        }
        else
        {
            foreach (var (taxName, terms) in taxonomies.Taxonomies)
            {
                // 分类列表页自身（/tags、/categories）
                var listRel = "/" + taxName.Trim('/') + "/";
                lookup.Add(new PageContext
                {
                    Title = taxName,
                    Content = "",
                    RelPermalink = listRel,
                    Permalink = Flint.Core.Templates.TemplateResource.OriginOf(config.BaseURL) + listRel,
                    Date = terms.Count > 0
                        ? terms.SelectMany(t => t.Pages).Where(p => p.Date != DateTimeOffset.MinValue).Select(p => p.Date).DefaultIfEmpty(DateTimeOffset.Now).Max()
                        : DateTimeOffset.Now,
                    Tags = [],
                    Categories = [],
                    WordCount = 0,
                    ReadingTime = TimeSpan.Zero,
                    Kind = "taxonomy",
                    Type = taxName
                });
                foreach (var term in terms)
                {
                    var rel = term.Permalink ?? "/";
                    var origin = Flint.Core.Templates.TemplateResource.OriginOf(config.BaseURL);
                    if (rel.StartsWith(origin, StringComparison.OrdinalIgnoreCase))
                    {
                        rel = rel[origin.Length..];
                    }
                    if (!rel.StartsWith('/'))
                    {
                        rel = "/" + rel;
                    }
                    lookup.Add(new PageContext
                    {
                        Title = term.Name,
                        Content = "",
                        RelPermalink = rel,
                        Permalink = origin + rel,
                        Date = term.Pages.Count > 0 ? term.Pages.Max(p => p.Date) : DateTimeOffset.Now,
                        Tags = [],
                        Categories = [],
                        WordCount = 0,
                        ReadingTime = TimeSpan.Zero,
                        Kind = "term",
                        Type = taxName
                    });
                }
            }
            if (lookupCacheKey is not null && lookup.Count > 0)
            {
                _lookupProjectionCache[lookupCacheKey] = lookup;
            }
        }
        // 分类查找注册表（2026-10-21：经 BuildRenderStateAccess，不再静态调用
        // ScribanTemplateRenderer——Scriban 侧经转发属性读取同一份状态）
        BuildRenderStateAccess.SetTaxonomyLookupPages(lookup.Count > 0 ? lookup : null);

        // 当页面列表为空时，使用当前时间作为 LastChange
        var lastChange = pages.Count > 0
            ? pages.Max(p => p.LastMod ?? p.Date)
            : DateTimeOffset.Now;

        // 菜单链接线：config.Menus 静态定义 + 各页 front matter 声明共同汇入
        //（此前两条解析管线的产出在硬编码空 MenuCollection 处被丢弃）
        var menuBuilder = new MenuBuilder();
        foreach (var (menuName, items) in config.Menus.Menus)
        {
            foreach (var item in items)
            {
                menuBuilder.AddMenuItem(menuName, item);
            }
        }
        menuBuilder.AddFromPages(pages, p => p.MenuEntries);

        // render hook 内的 i18n 需要翻译表，但 hook 渲染发生在内容解析期
        //（早于本方法），故把翻译表快照回填给渲染器——同一构建内后续的 hook
        // 渲染（含增量重建）即可用上真实翻译（此前 hook 内 i18n 报函数未找到）。
        // router 模式经 SetTranslations 预存（P2-4：不触发 Scriban 懒构造——
        // 纯 Fluid 站点无 .html hook，翻译表用不上；Scriban 路径首次构造时应用）
        switch (_templateRenderer)
        {
            case ScribanTemplateRenderer direct:
                direct.Translations = translations ?? new Dictionary<string, string>();
                break;
            case TemplateEngineRouter router:
                router.SetTranslations(translations);
                break;
        }

        // 常规页 = Kind "page"（Hugo 语义：排除 home/section/taxonomy/term）。
        // 旧判据 `Type != "section"` 只挡住 section，首页（kind=home）混进集合——
        // `{{ range .Site.RegularPages }}` 会多出首页（实测：探测站 4 篇内容 +
        // 首页得 5 条，Hugo v0.166 同站点为 4 条）
        var regularPages = pages.Where(p => p.Kind == "page").ToList();

        return new SiteContext
        {
            Title = config.Title,
            BaseURL = config.BaseURL,
            Language = config.LanguageCode,
            Pages = pages,
            RegularPages = regularPages,
            Taxonomies = taxonomies,
            Menus = menuBuilder.Build(),
            Config = config,
            Data = siteData ?? new Dictionary<string, object>(),
            // 站点参数装配（曾缺失：模板 site.params.* 恒空——README 文档化的用法）
            Params = config.Params,
            BuildDate = DateTimeOffset.Now,
            LastChange = lastChange,
            // 多语言真实化（0.4.0）：IsMultiLingual/Languages 此前固定单语言。
            // Languages 按 weight 升序（同 weight 键序）；无 languages 配置时
            // 保持 [LanguageCode] 的既有形态（单语言站点零回归）
            IsMultiLingual = config.Languages.Count > 1,
            Languages = config.Languages.Count == 0
                ? [config.LanguageCode]
                : config.Languages
                    .OrderBy(kv => kv.Value.Weight)
                    .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                    .Select(kv => kv.Key)
                    .ToArray(),
            Translations = translations ?? new Dictionary<string, string>(),
            TranslationsByLanguage = translationsByLanguage ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(),
            PaginatorPages = regularPages.Take(Math.Max(1, config.Paginate)).ToList(),
            PaginatorTotalPages = Math.Max(1, (int)Math.Ceiling(regularPages.Count / (double)Math.Max(1, config.Paginate))),
            PaginatorPageNumber = 1,
        };
    }

    private async Task<List<RenderedPage>> RenderPagesAsync(
        List<PageContext> pages,
        SiteContext siteContext,
        SiteConfig config,
        BuildOptions options,
        ConcurrentBag<BuildError> errors,
        CancellationToken cancellationToken)
    {
        // 渲染产物按确定性序号收集（E7）：键 = renderTargets 序 × 8 + 格式序，
        // 并发完成顺序不影响去重胜者与最终列表顺序（跨构建产物稳定）
        var results = new System.Collections.Concurrent.ConcurrentDictionary<int, RenderedPage>();
        const int slotsPerTarget = 8;

        // 分页标记按构建清空：跨构建残留会让"这轮没分页"的列表页被误判为分页。
        // **无条件登记**（2026-10-21 架构居中于 Fluid：经 BuildRenderStateAccess，
        // 不再依赖 `is ScribanTemplateRenderer or TemplateEngineRouter` 类型检查——
        // 纯 Fluid 站点同样需要分页追踪和 .GetPage 查找）
        BuildRenderStateAccess.ResetPaginateTracking();
        // 登记全量页面：.GetPage 需要 section 页，而页面对象的构造快照可能只有常规页
        BuildRenderStateAccess.SetCurrentSitePages(pages);
        // 页面对象上的 .Site（`$page.site.params…`）需要站点对象
        BuildRenderStateAccess.SetCurrentSite(siteContext);

        // C1 分页多页产出（Hugo 语义）：列表页（home/section）的**第 1 页**始终产出
        //（就是列表页自身的 URL）；`/page/1/` 跳转页与 `/page/2..N/` 只在**模板调用过
        //  `.Paginate`** 时产出。探测实证（Hugo v0.166）：home 模板不调用 .Paginate 的
        // 站点没有 /page/N/，调用过的列表页则额外产出 /page/1/（canonical 跳转页）。
        // 故先只放第 1 页，其余等渲染完、看标记再补。
        // paginate <= 0 显式关闭分页（非列表页不受影响）
        var renderTargets = new List<PageContext>(pages.Count);
        // renderTargets 序（确定性序号来源，E7）
        var renderTargetIndexes = new Dictionary<PageContext, int>(ReferenceEqualityComparer.Instance);
        var paginatedLists = new List<(PageContext Page, IReadOnlyList<PageContext> Items, int TotalPages)>();
        // **隐式分页器的集合 = RegularPages**（Hugo v0.166 实测）：home 模板只读
        // `.Paginator`（不调 `.Paginate`）时，Hugo 按 **.RegularPages** 切片——
        // 首页的 `.Pages` 是 3 条（一级子页 + 一级 section），而 pager 的
        // `TotalNumberOfElements` 是 5（站点全部常规页）、`TotalPages` 是 3。
        // 此前用 page.Pages 建隐式 pager：集合少 2 条 → m10c/monochrome 少产出
        // `/page/2/`、`/page/3/`（矩阵里这两个主题"仅 Hugo"缺页的成因）
        var regularPagesForPager = pages.Where(p => p.Kind == "page").ToList();
        foreach (var page in pages)
        {
            if ((page.Kind is "home" or "section") && config.Paginate > 0)
            {
                // home 的 RegularPages = 站点全部常规页；section 的 = 其下常规页
                //（Flint 的 section .Pages 即常规页集合，两者同源）
                var items = page.Kind == "home"
                    ? regularPagesForPager
                    : page.Pages ?? [];
                var totalPages = Math.Max(1,
                    (int)Math.Ceiling(items.Count / (double)config.Paginate));
                var firstPager = PaginatorView.Create(
                    items, 1, config.Paginate,
                    page.RelPermalink, config.PaginatePath);
                // WithPaginator 返回克隆实例：确定性序号以进 renderTargets 的实例为键
                var paginatedTarget = page.WithPaginator(firstPager, config.BaseURL);
                renderTargetIndexes.Add(paginatedTarget, renderTargets.Count);
                renderTargets.Add(paginatedTarget);
                paginatedLists.Add((page, items, totalPages));
                continue;
            }
            renderTargetIndexes.Add(page, renderTargets.Count);
            renderTargets.Add(page);
        }

        // 优化：批量处理以减少并发调度开销
        // 渲染次序：home 页**先串行渲染**、其余页再分批并行（对齐 Hugo 的页面渲染次序）。
        // 主题常在 home 里把跨页数据写入 .Site.Store（FixIt 的
        // `$.Store.Set "mainSectionPages"` 之后由 single/footer.html 读取），
        // 分批并行会让读取先于写入 → "$pages.Prev for a null object"
        foreach (var homePage in renderTargets.Where(p => p.Kind == "home"))
        {
            await RenderOneAsync(homePage, cancellationToken).ConfigureAwait(false);
        }

        // B4.1（2026-12-09）：逐页并行（原 Chunk(20) 批内串行——长尾页拖住
        // 整批，实际并行度只有批级）。确定性序号已预分配，完成顺序不影响产物
        await Parallel.ForEachAsync(
            renderTargets.Where(p => p.Kind != "home"),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = options.Parallelism,
                CancellationToken = cancellationToken
            },
            async (page, ct) => await RenderOneAsync(page, ct).ConfigureAwait(false));

        async ValueTask RenderOneAsync(PageContext page, CancellationToken ct)
        {
                {
                    // 确定性序号（E7）：键 = renderTargets 序 × 槽位数 + 格式序
                    renderTargetIndexes.TryGetValue(page, out var targetIndex);
                    try
                    {
                        // A 组：页面感知候选链（对齐 Hugo lookup order）。
                        // kind 来自树节点（home/section/page），layout/type/section 参与
                        // 候选级排序——此前只按单一名字全局加权，导致 section/type 目录
                        // 模板互相污染（Ananke 的 page/single.html 实测吞掉全站）
                        var baseQuery = BuildPageTemplateQuery(page);

                        // 输出格式：页面级 outputs 覆盖（对齐 Hugo），空则仅 html。
                        // 格式变体模板由候选链按 .{format} 后缀解析（含主题回退）
                        var formats = page.Outputs.Count > 0
                            ? page.Outputs
                            : (IReadOnlyList<string>)["html"];

                        var formatOrdinal = 0;
                        foreach (var formatName in formats)
                        {
                            var format = OutputFormats.Resolve(formatName);
                            if (format is null)
                            {
                                continue;
                            }

                            var context = new TemplateContext
                            {
                                Page = page,
                                Site = siteContext,
                                Data = siteContext.Data,
                                IsSingle = baseQuery.Kind == "page",
                                // 随 kind 分派同步置位：首页/列表页模板的 is_home/is_list
                                // 判断依赖此标志（taxonomy 路径已设 IsList，此处对齐）
                                IsHome = baseQuery.Kind == "home",
                                IsList = baseQuery.Kind == "section",
                                // 模板全局 pages：Hugo 的列表页 .Pages 等价物。
                                // 此前未设置 → 全局 `pages` 回落空列表，使
                                // `{{ range .Pages }}`（转换为 pages）渲染空
                                // （mini fixture 实测）
                                Pages = page.Pages
                            };

                            // 非 html 格式：候选链已带格式后缀，未命中物理模板即跳过
                            //（格式互不替代，不回退 html 主形态——PageOutputFormats 契约）
                            if (!IsHtmlFormat(format.Name) &&
                                !_templateRenderer.PageTemplateExists(baseQuery with { OutputFormat = format.Name }))
                            {
                                continue;
                            }

                            var html = await _templateRenderer.RenderPageAsync(
                                baseQuery with { OutputFormat = format.Name },
                                context,
                                ct);

                            RegisterRenderedDependencies(context);
                            var seq = targetIndex * slotsPerTarget + formatOrdinal;
                            var rendered = new RenderedPage
                            {
                                OutputPath = GetOutputPathForFormat(page.RelPermalink, format, options.OutputPath),
                                Content = html,
                                Sequence = seq
                            };
                            // 渲染即写盘（T4.1）：normalize+落盘在渲染线程完成，渲染尾部
                            // 与磁盘 IO 重叠；Content 落盘后置空（万页不驻留全部 HTML）
                            await TryWriteRenderedPageNowAsync(rendered, ct);
                            results[seq] = rendered;
                            formatOrdinal++;
                        }
                    }
                    catch (Flint.Core.Templates.TemplateNotFoundException) when (options.MissingLayout == MissingLayoutBehavior.Skip)
                    {
                        // 宽容模式：缺模板页面跳过（对齐 Hugo 大规模"带病通过"语义），
                        // 错误不累积——页面声明了引擎无对应布局的 layout 时可选此路径
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        errors.Add(new BuildError
                        {
                            FilePath = page.RelPermalink,
                            Line = 0,
                            Column = 0,
                            Message = ex.Message,
                            ErrorCode = "RENDER001"
                        });
                    }
                }
        }

        // 补页段确定性序号：从 renderTargets 槽位之后的连续段分配（循环确定 → 序确定），
        // 与主序号共用一张索引表（RenderBatchAsync 单表查询）
        var extraSeq = renderTargets.Count * slotsPerTarget;

        // 模板确证分页的列表页：补 /page/1/ 跳转页与 /page/2..N/
        var extraTargets = new List<PageContext>();
        foreach (var (listPage, defaultItems, _) in paginatedLists)
        {
            if (!BuildRenderStateAccess.WasPaginateInvoked(listPage.RelPermalink))
            {
                continue;
            }

            // 模板给 .Paginate 传了**显式集合/页大小**时以它为准（Hugo 语义）：
            // 分页页数与每页内容都按该集合与尺寸切片（papermod/m10c 的 home 实测；
            // loveit 的 home 传 `$posts.paginate`=6，按站点 2 算会多出 /page/2/）
            var registration = BuildRenderStateAccess.GetPaginateCollection(listPage.RelPermalink);
            var items = registration?.Items ?? defaultItems;
            var pageSize = registration is { Size: > 0 } ? registration.Size : config.Paginate;
            var totalPages = Math.Max(1,
                (int)Math.Ceiling(items.Count / (double)Math.Max(1, pageSize)));

            var firstPagePath = $"{listPage.RelPermalink.TrimEnd('/')}/{config.PaginatePath}/1/";
            var redirect = new RenderedPage
            {
                OutputPath = GetOutputPathForFormat(firstPagePath, OutputFormats.Html, options.OutputPath),
                Content = BuildPaginationRedirectPage(
                    listPage.Permalink ?? listPage.RelPermalink),
                Sequence = extraSeq
            };
            await TryWriteRenderedPageNowAsync(redirect, cancellationToken);
            results[extraSeq] = redirect;
            extraSeq++;

            for (var pageNumber = 2; pageNumber <= totalPages; pageNumber++)
            {
                var pager = PaginatorView.Create(
                    items, pageNumber, pageSize,
                    listPage.RelPermalink, config.PaginatePath);
                var pagerTarget = listPage.WithPaginator(pager, config.BaseURL);
                renderTargetIndexes.Add(pagerTarget, extraSeq);
                extraTargets.Add(pagerTarget);
                extraSeq += slotsPerTarget;
            }
        }

        if (extraTargets.Count > 0)
        {
            // 补页并行渲染（T3.2，原串行 Chunk 逐批 await）：补页间无次序依赖
            //（分页确证已完成，页面级 Store 独立），序号已预分配故确定性不受影响。
            // B4.1：与主段同口径逐页并行，不再按批串行
            await Parallel.ForEachAsync(
                extraTargets,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = options.Parallelism,
                    CancellationToken = cancellationToken
                },
                async (page, ct) => await RenderOneAsync(page, ct).ConfigureAwait(false));
        }

        // 按确定性序号输出（E7）：并发完成顺序不影响列表顺序与去重胜者
        return [.. results.Values.OrderBy(p => p.Sequence)];
    }

    /// <summary>
    /// 分页跳转页内容：Hugo 对 <c>/page/1/</c> 的产出形态（canonical + meta refresh
    /// 指向列表页本体），用于把分页 URL 归并到规范 URL
    /// </summary>
    internal static string BuildPaginationRedirectPage(string canonicalUrl)
    {
        // canonicalUrl 经 permalink/slug（用户可控）：属性与文本编码（B2，R1 审计 HYG-B2）
        var enc = System.Net.WebUtility.HtmlEncode(canonicalUrl);
        return "<!DOCTYPE html>\n<html>\n\t<head>\n" +
            $"\t\t<title>{enc}</title>\n" +
            $"\t\t<link rel=\"canonical\" href=\"{enc}\">\n" +
            "\t\t<meta charset=\"utf-8\">\n" +
            $"\t\t<meta http-equiv=\"refresh\" content=\"0; url={enc}\">\n" +
            "\t</head>\n</html>\n";
    }

    private async Task<RenderedPage?> GenerateHomePageAsync(
        SiteContext siteContext,
        SiteConfig config,
        BuildOptions options,
        ConcurrentBag<BuildError> errors,
        CancellationToken cancellationToken)
    {
        try
        {
            // A 组候选链：index → home → list（home.html 为 Hugo 0.146+ 标准名，
            // 此前硬编码 index 导致仅用 home.html 的主题首页渲染为空）
            var homeQuery = new PageTemplateQuery { Kind = "home" };

            // 无任何 home 布局（含 _default 兜底）时不做兜底页——树中 home 页
            // 已由 RenderPagesAsync 处理，此处仅补手建场景
            if (!_templateRenderer.PageTemplateExists(homeQuery))
            {
                return null;
            }

            // 创建首页上下文
            // **日期留零值**再派生（Hugo v0.166 探针：home/section/taxonomy/term 的
            // `.Date`/`.Lastmod` 都是"后代页面里的最大日期"；此前写 DateTimeOffset.Now
            // → 列表页页脚显示构建当天，techdoc 的 "Last updated on …" 实测）
            var pageContext = new PageContext
            {
                Title = config.Title,
                Content = "",
                Permalink = config.BaseURL,
                // 子路径构建时首页 rel 带前缀（Hugo 语义）
                RelPermalink = Flint.Core.Templates.TemplateResource.BasePathOf(config.BaseURL) + "/",
                Date = DateTimeOffset.MinValue,
                Tags = [],
                Categories = [],
                WordCount = 0,
                ReadingTime = TimeSpan.Zero,
                Type = "home",
                Kind = "home"
            };
            pageContext = WithDerivedListDates(pageContext, siteContext.RegularPages, []);

            var context = new TemplateContext
            {
                Page = pageContext,
                Site = siteContext,
                Data = siteContext.Data,
                IsHome = true
            };

            var html = await _templateRenderer.RenderPageAsync(homeQuery, context, cancellationToken);
            RegisterRenderedDependencies(context);
            // 模板命中却产出空内容（典型：裸 {{ define "main" }} 未配套 baseof）视为
            // 首页生成失败——静默写空 index.html 比报错更贵（Ananke 目录形态实证）
            if (string.IsNullOrWhiteSpace(html))
            {
                errors.Add(new BuildError
                {
                    FilePath = "/",
                    Line = 0,
                    Column = 0,
                    Message = "首页模板产出为空（检查 home/index 模板的 block 与 baseof 配套）",
                    ErrorCode = "HOME001"
                });
                return null;
            }

            var homePage = new RenderedPage
            {
                OutputPath = Path.Combine(options.OutputPath, "index.html"),
                Content = html
            };
            // 渲染即写盘（T4.1）：与常规页同路径；序号 0 段位（home 兜底页与树版 home
            // 互斥生成，路径不冲突）
            await TryWriteRenderedPageNowAsync(homePage, cancellationToken);
            return homePage;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            errors.Add(new BuildError
            {
                FilePath = "/",
                Line = 0,
                Column = 0,
                Message = $"首页生成失败: {ex.Message}",
                ErrorCode = "HOME001"
            });
            return null;
        }
    }

    /// <summary>
    /// 词条 → 页面对象（Hugo 的 taxonomy 列表页 .Pages 语义：列出各词条页）。
    /// 词条本身不是内容页，故用最小 PageContext 投影（title/permalink/date），
    /// 使主题的 .Pages.ByDate 排序与 .Title/.RelPermalink 访问可用
    /// </summary>
    private static IReadOnlyList<PageContext> BuildTermPages(
        IReadOnlyList<TaxonomyTerm>? terms,
        SiteConfig config)
    {
        if (terms is null || terms.Count == 0)
        {
            return [];
        }

        var list = new List<PageContext>(terms.Count);
        foreach (var term in terms)
        {
            // 只剥 **origin**：baseURL 子路径要留在 rel 里（Hugo 语义）。
            // 此前剥整段 baseURL，子路径随 origin 一起丢失
            var rel = term.Permalink ?? "/";
            var termOrigin = Templates.TemplateResource.OriginOf(config.BaseURL);
            if (rel.StartsWith(termOrigin, StringComparison.OrdinalIgnoreCase))
            {
                rel = rel[termOrigin.Length..];
            }
            if (!rel.StartsWith('/'))
            {
                rel = "/" + rel;
            }

            // 词条页的"日期"取该词条下最新文章（用于 ByDate 排序，对齐 Hugo 的
            // 词条页 Date = 其页面集合的最近日期）
            var date = term.Pages.Count > 0
                ? term.Pages.Max(p => p.Date)
                : DateTimeOffset.Now;

            list.Add(new PageContext
            {
                Title = term.Name,
                Content = "",
                Permalink = term.Permalink ?? config.BaseURL,
                RelPermalink = rel,
                Date = date,
                Tags = [],
                Categories = [],
                WordCount = 0,
                ReadingTime = TimeSpan.Zero,
                Type = "term",
                Kind = "term",
                Pages = term.Pages
            });
        }

        return list;
    }

    /// <summary>
    /// 词条裁剪键：分类名 + 分隔符 + 规范化词条名（与 <see cref="TaxonomyService"/> 的
    /// 词条归一化同口径）。键集恒用 OrdinalIgnoreCase 比较，词条大小写差异不产生漏渲
    /// </summary>
    internal static string TermKey(string taxonomyName, string termName) =>
        string.Concat(taxonomyName, "\u0001", TaxonomyService.NormalizeTerm(termName));

    /// <param name="onlyTerms">
    /// 增量裁剪（可选）：非 null 时只渲染集合内的词条页（键由 <see cref="TermKey"/> 生成），
    /// 列表页（无 TermName）始终渲染。用于"改一个页面的 tags"只重产受影响词条，
    /// 而不是全量重渲（fixit 106 页 / 508 词条页实测：全量 16.5s，受影响词条量级 ~0.5s）
    /// </param>
    private async Task<List<RenderedPage>> GenerateTaxonomyPagesAsync(
        TaxonomyCollection taxonomies,
        SiteContext siteContext,
        SiteConfig config,
        BuildOptions options,
        ConcurrentBag<BuildError> errors,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? onlyTerms = null)
    {
        var results = new List<RenderedPage>();
        // 并行渲染段的收集容器（T3.1）：渲染完成后按确定性序号合并进 results
        var concurrentResults = new ConcurrentBag<RenderedPage>();
        // TaxonomyFeedContexts 是实例 List 字段（sitemap/feed 消费），并行首屏渲染下加锁保护
        var feedGate = new object();

        // disableKinds 消费点：taxonomy/term 分类页可被配置禁用（对齐 Hugo kind 语义）。
        // 两者独立判定——此前 && 连接，只禁 taxonomy 或只禁 term 单独配置时不生效
        var disabled = config.DisableKinds;
        var taxonomyDisabled = disabled.Contains("taxonomy", StringComparer.OrdinalIgnoreCase);
        var termDisabled = disabled.Contains("term", StringComparer.OrdinalIgnoreCase);
        if (taxonomyDisabled && termDisabled)
        {
            return results;
        }

        var taxonomyService = new TaxonomyService(config.BaseURL, TaxonomyService.FromConfigured(config.Taxonomies));
        var paginationService = new PaginationService(config.PaginatePath, config.Paginate);
        var generator = new TaxonomyPageGenerator(taxonomyService, paginationService);

        var taxonomyPages = generator.GeneratePages(taxonomies, config.Paginate);

        // 分页产出（Hugo 语义）：先只渲染第 1 页；`/page/N/`(N≥2) 与 `/page/1/`
        // 跳转页待确认"该词条/分类页的模板确实分页"（访问过 .Paginate/.Paginator）
        // 再产出——Hugo 的分页页由模板调用驱动，不是站点级预生成
        var deferred = new List<TaxonomyPageInfo>();
        var firstRenders = new List<(TaxonomyPageInfo Page, int Seq)>();
        var seqCounter = TaxonomySequenceBase;
        foreach (var taxPage in taxonomyPages)
        {
            // 列表页（无 TermName）受 "taxonomy" 控制，term 页受 "term" 控制
            if (taxPage.TermName is null ? taxonomyDisabled : termDisabled)
            {
                continue;
            }
            // 增量裁剪：只重产受影响词条（列表页 TermName 为 null，不受裁剪）
            if (onlyTerms is not null && taxPage.TermName is not null &&
                !onlyTerms.Contains(TermKey(taxPage.TaxonomyName, taxPage.TermName)))
            {
                continue;
            }
            if (taxPage.PageNumber > 1)
            {
                deferred.Add(taxPage);
                continue;
            }
            // 序号在进入并行渲染前预分配（T3.1）：循环顺序确定 → 序确定，
            // 并发完成顺序不影响产物顺序与去重胜者
            firstRenders.Add((taxPage, seqCounter++));
        }

        // 首屏页并行渲染（T3.1，原完全串行）：页间无次序依赖——页面级 Store
        // 每页独立实例（LazyPageObject 构造期建），home-first 的跨页写读次序约束
        // 只存在于第 8 阶段且已单独处理；Scriban 渲染路径并发安全（第 8 阶段
        // 同机制已并行）
        await Parallel.ForEachAsync(
            firstRenders,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(1, options.Parallelism),
                CancellationToken = cancellationToken
            },
            async (entry, ct) =>
            {
                await RenderTaxonomyPageAsync(entry.Page, entry.Seq, ct).ConfigureAwait(false);
            });

        // `/page/1/` 跳转页：模板确实分页的 term/分类列表页都要（与总页数无关）
        foreach (var (firstPage, _) in firstRenders)
        {
            var baseRel = BaseRelPermalinkOf(firstPage);
            if (!BuildRenderStateAccess.WasPaginateInvoked(baseRel))
            {
                continue;
            }
            var redirect = new RenderedPage
            {
                OutputPath = GetOutputPathForFormat(
                    $"{baseRel.TrimEnd('/')}/{config.PaginatePath}/1/", OutputFormats.Html, options.OutputPath),
                Content = BuildPaginationRedirectPage($"{config.BaseURL.TrimEnd('/')}{baseRel}"),
                // 高段位确定性序号（E7）：分类页段从 10⁹ 起，去重时不与主渲染序抢胜
                Sequence = seqCounter++
            };
            await TryWriteRenderedPageNowAsync(redirect, cancellationToken);
            results.Add(redirect);
        }

        // `/page/N/`(N≥2)：同为模板分页确证后才产出
        var deferredRenders = new List<(TaxonomyPageInfo Page, int Seq)>();
        foreach (var taxPage in deferred)
        {
            var baseRel = BaseRelPermalinkOf(taxPage);
            if (!BuildRenderStateAccess.WasPaginateInvoked(baseRel))
            {
                continue;
            }

            // **页数以模板实际分页的集合为准**：模板传了显式集合/尺寸时（登记在册），
            // 超出该集合页数的 `/page/N/` 不该产出——hugo-paper 的 list.html 在 /tags/ 上
            // 算的是 `union .RegularPages .Sections`（taxonomy 页上为空集）→ Hugo 只产出
            // `/tags/page/1/`，此前按"词条页数量"产到 page/2（门禁④报不对称）
            var reg = BuildRenderStateAccess.GetPaginateCollection(baseRel);
            if (reg is not null)
            {
                var size = reg.Size > 0 ? reg.Size : config.Paginate;
                var total = Math.Max(1, (int)Math.Ceiling(reg.Items.Count / (double)Math.Max(1, size)));
                if (taxPage.PageNumber > total)
                {
                    continue;
                }
            }

            deferredRenders.Add((taxPage, seqCounter++));
        }

        await Parallel.ForEachAsync(
            deferredRenders,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(1, options.Parallelism),
                CancellationToken = cancellationToken
            },
            async (entry, ct) =>
            {
                await RenderTaxonomyPageAsync(entry.Page, entry.Seq, ct).ConfigureAwait(false);
            });

        results.AddRange(concurrentResults);
        // 确定性序输出（E7/T3.1）
        results.Sort(static (a, b) => a.Sequence.CompareTo(b.Sequence));
        return results;

        string BaseRelPermalinkOf(TaxonomyPageInfo taxPage)
        {
            var rel = RelPermalinkOf(taxPage);
            var suffix = $"/{config.PaginatePath}/{taxPage.PageNumber}/";
            return rel.EndsWith(suffix, StringComparison.Ordinal)
                ? rel[..^suffix.Length] + "/"
                : rel;
        }

        // 从完整 URL 中提取相对路径（taxonomy/term 页共用）。
        // 只剥 **origin**（保留 baseURL 子路径前缀，Hugo 语义）
        string RelPermalinkOf(TaxonomyPageInfo taxPage)
        {
            var rel = taxPage.Permalink ?? "/";
            var taxOrigin = Templates.TemplateResource.OriginOf(config.BaseURL);
            if (rel.StartsWith(taxOrigin, StringComparison.OrdinalIgnoreCase))
            {
                rel = rel[taxOrigin.Length..];
            }
            return rel.StartsWith('/') ? rel : "/" + rel;
        }

        async Task RenderTaxonomyPageAsync(TaxonomyPageInfo taxPage, int seq, CancellationToken ct)
        {
            try
            {
                var relPermalink = RelPermalinkOf(taxPage);

                // 创建分类页面的上下文
                var isTaxonomyList = taxPage.PageType == TaxonomyPageType.TaxonomyList;
                var pageSize = Math.Max(1, config.Paginate);
                // taxonomy 列表页的集合 = **词条页集合**（Hugo 语义；分页切的就是它），
                // term 页则是该词条下的页面集合
                var taxonomyListItems = isTaxonomyList ? BuildTermPages(taxPage.Terms, config) : null;
                // **`.Pages` 是全集，当前页切片只在 pager**（Hugo v0.166 实测：
                // /tags/ 的 `.Pages` = 全部词条页 3 条，即使本页只显示 2 条——
                // `TotalNumberOfElements` = 3、`TotalPages` = 2）。
                // 此前把 `.Pages` 设成"本页切片"（2 条）→ 主题写
                // `range (.Paginate .Pages).Pages`（clarity 的 archive.html）拿到 2 条 →
                // 页数算成 1 → 少产出 /tags/page/2/；也会让 `.Pages | len` 之类的计数偏小
                var pageItems = isTaxonomyList ? taxonomyListItems! : taxPage.Pages ?? [];
                var pageContext = new PageContext
                {
                    // 标题按 Hugo 规则生成（TaxonomyService.HugoTitle 有探针依据）：
                    // taxonomy 列表页 → 复数名（'-'→空格）Title 化；term 页 → 词条值 Title 化
                    Title = isTaxonomyList
                        ? TaxonomyService.HugoTitle(taxPage.TaxonomyPlural ?? taxPage.TaxonomyName, dashToSpace: true)
                        : TaxonomyService.HugoTitle(taxPage.TermName ?? taxPage.TaxonomyName, dashToSpace: false),
                    Content = "",
                    Permalink = taxPage.Permalink ?? "/",
                    RelPermalink = relPermalink,
                    // 同 home/section：日期从自身集合派生（探针：taxonomy/term 页的
                    // `.Date`/`.Lastmod` = 其页面集合里的最大日期）
                    Date = DateTimeOffset.MinValue,
                    Tags = [],
                    Categories = [],
                    WordCount = 0,
                    ReadingTime = TimeSpan.Zero,
                    // **.Type = 分类名**（"tags"/"categories"），不是 kind 名——Hugo v0.166
                    // 探针：`/tags/`（taxonomy 列表页）与 `/tags/x/`（term 页）的 `.Type`
                    // 都是 `tags`、`.Kind` 才是 taxonomy/term。主题据此分支
                    //（github-style 的 posts.html：`{{ if eq .Type "tags" }}` 决定渲染
                    // 结果条数/筛选条，Type 错则整段文章列表不渲染——实测该页在 Flint 下只剩
                    // "no results" 分支）。Kind 仍承载模板查找链维度
                    Type = taxPage.TaxonomyName ?? "taxonomy",
                    Kind = isTaxonomyList ? "taxonomy" : "term",
                    TaxonomyName = taxPage.TaxonomyName,
                    TaxonomySingular = taxPage.TaxonomySingular,
                    TaxonomyPlural = taxPage.TaxonomyPlural,
                    // 模板 page.pages 与 page.terms 的数据源。
                    // Hugo 语义：taxonomy 列表页的 .Pages 是**词条页集合**
                    // （主题用 `{{ range .Pages.ByDate }}` 列出全部标签）——
                    // 此前只给 term 页设 Pages，taxonomy 页为 null，使
                    // `page.pages.by_date` 报 null（mini fixture 实测）
                    Pages = pageItems,
                    Terms = taxPage.Terms,
                    // 分页器：Hugo 的 list 类页面（含 taxonomy/term）恒有 .Paginator，
                    // 主题直接访问 .TotalPages/.Pagers 而不加 with 保护——
                    // 缺省时模板报 "Cannot get the member $pag.TotalPages for a null object"
                    // （mini 主题 fixture 实证）。空集合也有一页（对齐 Hugo）。
                    // 分页对象与 .Pages 同源：taxonomy 列表页分页的是**词条页集合**
                    //（Hugo 实测：/tags/ 的 .Paginator 切词条页 → 产出 /tags/page/2/；
                    //  此前用 taxPage.Pages（taxonomy 页为 null）→ 恒 1 页，缺 /tags/page/2/）
                    // **基准 URL 用列表根**（`/tags/`），不是 pager 页自身的
                    // `/tags/page/2/`——否则 `next.url` / `url` 会二次拼接成
                    // `/tags/page/2/page/2/`（hugo-coder 实测）
                    Paginator = PaginatorView.Create(
                        taxonomyListItems ?? (taxPage.Pages ?? []),
                        taxPage.PageNumber,
                        pageSize,
                        BaseRelPermalinkOf(taxPage),
                        config.PaginatePath)
                };

                // 分类页的派生日期（探针：taxonomy/term 的 .Date/.Lastmod = 集合内最大日期）
                pageContext = WithDerivedListDates(pageContext, pageItems, []);
                // 仅**第 1 页**入列：RSS 只对列表页本体产出（/tags/index.xml、/tags/x/index.xml）
                if (taxPage.PageNumber == 1)
                {
                    lock (feedGate)
                    {
                        TaxonomyFeedContexts.Add(pageContext);
                    }
                }

                var context = new TemplateContext
                {
                    Page = pageContext,
                    Site = siteContext,
                    IsList = true,
                    // term 页注入词条专属页面集合（Hugo .Pages 语义）：
                    // 此前 term 模板的 site.regular_pages 会列出全站页面而非该词条页面
                    Pages = taxPage.Pages
                };

                // A 组候选链：{taxonomy}/terms → {taxonomy}/taxonomy → ... → list，
                // 未命中物理模板时渲染器回退内置模板（taxonomy/term/list）
                var query = BuildPageTemplateQuery(pageContext);
                var html = await _templateRenderer.RenderPageAsync(query, context, ct);
                RegisterRenderedDependencies(context);
                var rendered = new RenderedPage
                {
                    OutputPath = GetOutputPath(relPermalink, options.OutputPath),
                    Content = html,
                    // 高段位确定性序号（E7/T3.1）：进入并行前已预分配
                    Sequence = seq
                };
                // 渲染即写盘（T4.1/T3.1）：并行分类页同样在渲染线程落盘
                await TryWriteRenderedPageNowAsync(rendered, ct);
                concurrentResults.Add(rendered);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add(new BuildError
                {
                    FilePath = taxPage.Permalink ?? "unknown",
                    Line = 0,
                    Column = 0,
                    Message = ex.Message,
                    ErrorCode = "TAXONOMY001"
                });
            }
        }
    }
}
