// Flint 静态站点生成器
// Hugo 兼容 Liquid 过滤器（FLUID-MIGRATION-PLAN P4-2 第一批）：
// 新站点 Liquid 模板高频使用的文本/集合/i18n 函数族。Fluid 内置 72 个
// 过滤器（where/sort/map/reject/slice/join/replace/truncate/round/date 等）
// 之外的 Hugo 名在此补齐；文本函数经 TemplateTextFunctions 与 Scriban 侧
// 共用单一事实源。
//
// 分级（P4-1）：本批 = 新站点常用（T1）；deferred（T2，差异清单登记）：
// findRE/replaceRE（正则，AOT 下需 source-gen）、group/apply/seq、
// path.*/strings.* 命名空间形态、resources.*/css.*/js.*（P4-3/P4-4）。

using System.Globalization;
using System.Runtime.InteropServices;
using Flint.Core.Content;
using Fluid;
using Fluid.Values;
using PageContext = Flint.Core.Abstractions.PageContext;
using SiteContext = Flint.Core.Abstractions.SiteContext;

namespace Flint.Core.Templates;

/// <summary>
/// Hugo 名过滤器注册：text/content/collections/i18n 家族。
/// 全部为纯函数或经 AmbientValues 取每渲染数据，AOT 安全
/// </summary>
internal sealed class FluidHugoFilters
{
    /// <summary>AmbientValues 键：站点翻译表（i18n 过滤器用）</summary>
    internal const string TranslationsKey = "__flint_fluid_translations";

    private static readonly MarkdownParser SharedMarkdown = new();

    /// <summary>
    /// Fluid 内置 where 委托（注册时抢在覆盖前捕获）。AddFilter 是纯字典
    /// 覆盖——不捕获就拿不到内置实现：原实现查不存在的 "__builtin_where"
    /// 键，两参退化为自研相等比较、一参真值过滤静默不过滤（2026-10-22
    /// 修复，FluidHugoWhereTests 锁定两参/一参/三参三形态）
    /// </summary>
    private Func<FluidValue, FilterArguments, TemplateContext, ValueTask<FluidValue>>? _builtinWhere;

    /// <summary>注册全部 Hugo 名过滤器（渲染器构造时调用一次）</summary>
    public void Register(FilterCollection filters)
    {
        var f = filters;
        // ---- where 运算符包装（2026-10-21：Fluid 内置 where 只支持两形态，
        // Hugo 的三参运算符形态 !=/>/</in/not in 会被静默当作相等比较——注册
        // 包装拦截三参+已知运算符，按 Hugo 语义求值，否则委托内置）----
        // 先捕获内置再覆盖（lambda 适配为统一委托形态，与内置具名委托类型解耦）
        if (f.TryGetValue("where", out var builtinWhere) && builtinWhere is not null)
        {
            _builtinWhere = (input, args, ctx) => builtinWhere(input, args, ctx);
        }
        f.AddFilter("where", Where);
        // ---- 文本族（与 Scriban 侧共用 TemplateTextFunctions）----
        f.AddFilter("titleize", Titleize);
        f.AddFilter("title", Titleize);
        f.AddFilter("humanize", Humanize);
        f.AddFilter("urlize", Urlize);
        f.AddFilter("anchorize", Urlize);
        f.AddFilter("singularize", Singularize);
        f.AddFilter("pluralize", Pluralize);
        // ---- 内容族 ----
        f.AddFilter("markdownify", Markdownify);
        f.AddFilter("plainify", Plainify);
        f.AddFilter("jsonify", Jsonify);
        // safe* 系列返回显式 SafeString 类型（B0.4 第 2 项）：输出仍是原文，
        // 但类型可区分"已声明安全"的字符串，为严格转义模式留判定依据
        f.AddFilter("safe_html", SafeHtml);
        f.AddFilter("safeHTML", SafeHtml);
        f.AddFilter("safe_css", SafeHtml);
        f.AddFilter("safe_js", SafeHtml);
        f.AddFilter("safe_url", SafeHtml);
        f.AddFilter("safe_attr", SafeHtml);
        // ---- 集合族（Fluid 内置 where/sort/map/reject/slice 之外的 Hugo 名）----
        f.AddFilter("delimit", Delimit);
        f.AddFilter("after", After);
        f.AddFilter("union", Union);
        f.AddFilter("intersect", Intersect);
        f.AddFilter("complement", Complement);
        // ---- 序列/分组族（Hugo group/apply/seq/shuffle；P4-2 补齐）----
        f.AddFilter("group", Group);
        f.AddFilter("apply", Apply);
        f.AddFilter("seq", Seq);
        f.AddFilter("shuffle", Shuffle);
        // ---- path 族（Hugo path.* 的过滤器形态；P4-2 补齐）----
        f.AddFilter("path_base", PathBase);
        f.AddFilter("path_dir", PathDir);
        f.AddFilter("path_ext", PathExt);
        f.AddFilter("path_join", PathJoin);
        f.AddFilter("path_split", PathSplit);
        // ---- 正则族（Hugo findRE/replaceRE；[GeneratedRegex] source-gen，AOT 安全）----
        f.AddFilter("find_re", FindRe);
        f.AddFilter("findre", FindRe);
        f.AddFilter("replace_re", ReplaceRe);
        f.AddFilter("replacere", ReplaceRe);
        // ---- i18n ----
        f.AddFilter("i18n", I18n);
        f.AddFilter("T", I18n);
        // ---- 分页（Hugo .Paginate 的 Liquid 等价；2026-10-21 补 Fluid 侧追踪）----
        // {{ pages | paginate: 10 }}：标记当前列表页被模板分页，登记显式集合与页大小。
        // 返回输入不变（分页器已由 PageContext.Paginator 预绑，过滤器只做追踪登记）
        f.AddFilter("paginate", Paginate);
        // ---- Hugo 高频文本/集合过滤器补齐（2026-10-21：Scriban 侧全有对应函数，
        //      Fluid 侧缺失——Liquid 的 in 是 for 关键字不是过滤器，用 contains/in_str
        //      表达 Hugo 的 in 语义）----
        f.AddFilter("trim_prefix", TrimPrefix);
        f.AddFilter("trim_suffix", TrimSuffix);
        f.AddFilter("count_words", CountWords);
        f.AddFilter("count_runes", CountRunes);
        f.AddFilter("chomp", Chomp);
        f.AddFilter("first_upper", FirstUpper);
        f.AddFilter("contains", Contains);
        f.AddFilter("in_str", InStr);
        f.AddFilter("repeat", Repeat);
        f.AddFilter("html_unescape", HtmlUnescape);
        // ---- Hugo urls/collections/compare 过滤器（2026-10-21 补齐）----
        f.AddFilter("ref", Ref);
        f.AddFilter("relref", Ref);
        f.AddFilter("merge", Merge);
        f.AddFilter("symdiff", SymDiff);
        f.AddFilter("cond", Cond);
        f.AddFilter("param", Param);

        // ---- 内容智能（2026-11-20：Related 相关内容 + TOC 目录，评分/渲染核心
        //      与 Scriban 侧单一事实源）----
        f.AddFilter("related", Related);
        f.AddFilter("toc", Toc);
    }

    /// <summary>
    /// {{ page | related }} / {{ page | related: 5, min_score: 30 }}：
    /// 相关内容推荐（零配置，评分与 Scriban 侧 .Related 同源：keywords 100 /
    /// date 100 / tags 80 / categories 80）。候选集 = 当前页所属站点的
    /// regular_pages；位置参数 0 为数量上限（缺省全部），min_score 在调用点
    /// 过滤弱相关（Hugo 的 threshold 是配置文件级全局值，这里是逐调用点可调）
    /// </summary>
    private static ValueTask<FluidValue> Related(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var page = input.ToObjectValue(ctx) as PageContext;
        if (page is null || ctx.AmbientValues.TryGetValue(SiteKey, out var siteObj) is false ||
            siteObj is not SiteContext site)
        {
            return new(NilValue.Instance);
        }
        var limit = args.Count > 0 && !args.At(0).IsNil() ? (int)ToNumber(args.At(0), ctx) : 0;
        var minScore = 0;
        var ms = args["min_score"];
        if (!ms.IsNil())
        {
            minScore = (int)ToNumber(ms, ctx);
        }

        var scored = new List<(PageContext Page, int Score)>();
        foreach (var candidate in site.RegularPages)
        {
            if (ReferenceEquals(candidate, page) ||
                string.Equals(candidate.Permalink, page.Permalink, StringComparison.Ordinal))
            {
                continue;
            }
            var score = PagesRelatedFunction.Score(candidate, page);
            if (score > 0 && score >= minScore)
            {
                scored.Add((candidate, score));
            }
        }
        var ordered = scored
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Page.Date)
            .Select(x => x.Page);
        if (limit > 0)
        {
            ordered = ordered.Take(limit);
        }
        return new(FluidValue.Create(ordered.ToList(), ctx.Options));
    }

    /// <summary>
    /// {{ page | toc }} / {{ page | toc: 2, 3, class: 'my-toc' }}：
    /// 文章目录。锚点 id 复用 Markdown 管线 Headings 单源（与正文锚点天然一致），
    /// 渲染核心与 Scriban 侧 .Fragments.ToHTML 同源（TocRenderer）；class 参数
    /// 是 Hugo 硬编码 markup 之外的可定制出口
    /// </summary>
    private static ValueTask<FluidValue> Toc(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var page = input.ToObjectValue(ctx) as PageContext;
        if (page is null)
        {
            return new(FluidValue.Create("", ctx.Options));
        }
        var min = args.Count > 0 && !args.At(0).IsNil() ? (int)ToNumber(args.At(0), ctx) : 2;
        var max = args.Count > 1 && !args.At(1).IsNil() ? (int)ToNumber(args.At(1), ctx) : 3;
        var cssClass = args["class"];
        var html = Flint.Core.Content.TocRenderer.Render(
            page.Headings, min, max, ordered: false,
            cssClass: cssClass.IsNil() ? null : ToString(cssClass, ctx));
        return new(FluidValue.Create(html, ctx.Options));
    }

    // ---- 文本族 ----

    private static ValueTask<FluidValue> Titleize(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(TemplateTextFunctions.Titleize(ToString(input, ctx)), ctx.Options));

    private static ValueTask<FluidValue> Humanize(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(TemplateTextFunctions.Humanize(ToString(input, ctx)), ctx.Options));

    private static ValueTask<FluidValue> Urlize(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(TemplateTextFunctions.Urlize(ToString(input, ctx)), ctx.Options));

    private static ValueTask<FluidValue> Singularize(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(TemplateTextFunctions.Singularize(ToString(input, ctx)), ctx.Options));

    private static ValueTask<FluidValue> Pluralize(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        // {{ count | pluralize: singular, plural }}：计数形态（与 Scriban 侧
        // pluralize count singular plural 同语义）
        var count = ToNumber(input, ctx);
        var singular = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        var plural = args.Count > 1 ? ToString(args.At(1), ctx) : null;
        return new(FluidValue.Create(TemplateTextFunctions.Pluralize((int)count, singular, plural), ctx.Options));
    }

    // ---- 内容族 ----

    private static ValueTask<FluidValue> Markdownify(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var markdown = ToString(input, ctx);
        if (markdown.Length == 0)
        {
            return new(FluidValue.Create("", ctx.Options));
        }
        // 共享无钩子管道实例（MarkdownParser 管道只读，并发安全）
        return new(FluidValue.Create(SharedMarkdown.ToHtml(markdown), ctx.Options));
    }

    private static ValueTask<FluidValue> Plainify(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(TemplateTextFunctions.Plainify(ToString(input, ctx)), ctx.Options));

    private static ValueTask<FluidValue> Jsonify(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        // AOT 安全：JsonSerializer.Serialize(object) 对复杂 CLR 对象图形
        // （PageContext/SiteContext 等）在 NativeAOT 裁剪后可能抛
        // MissingMetadataException 或产生不完整 JSON。先尝试序列化，
        // 失败时回退到 ToString 形态（2026-10-21 审计修复）。
        // pragma 抑制：与 VYaml 配置解析路径同口径——模型图形由模板作者
        // 保证，try-catch 兜底运行时失败
#pragma warning disable IL2026, IL3050
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(input.ToObjectValue(ctx));
            return new(FluidValue.Create(json, ctx.Options));
        }
        catch (Exception)
        {
            return new(FluidValue.Create(input.ToStringValue(ctx), ctx.Options));
        }
#pragma warning restore IL2026, IL3050
    }

    private static ValueTask<FluidValue> Identity(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(input);

    /// <summary>
    /// safe* 系列（B0.4）：内容原样输出，类型包成 <see cref="SafeString"/>。
    /// Fluid 输出路径对未知对象取 ToString，SafeString.ToString 返回原文——行为不变
    /// </summary>
    private static ValueTask<FluidValue> SafeHtml(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(new SafeString(input.ToStringValue(ctx)), ctx.Options));

    // ---- 集合族 ----

    private static async ValueTask<FluidValue> Delimit(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        // Hugo delimit：delimit SEP [LAST]——末分隔符默认同 SEP
        var sep = args.Count > 0 ? ToString(args.At(0), ctx) : ", ";
        var last = args.Count > 1 ? ToString(args.At(1), ctx) : sep;
        var items = await ToStringListAsync(input, ctx);
        if (items.Count <= 1)
        {
            return FluidValue.Create(string.Join(sep, items), ctx.Options);
        }
        var head = string.Join(sep, items.Take(items.Count - 1));
        return FluidValue.Create(head + last + items[^1], ctx.Options);
    }

    private static async ValueTask<FluidValue> After(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        // Hugo after：after N——跳过前 N 个元素
        var n = args.Count > 0 ? (int)ToNumber(args.At(0), ctx) : 0;
        var items = await ToStringListAsync(input, ctx);
        return FluidValue.Create(items.Skip(Math.Max(0, n)).ToList(), ctx.Options);
    }

    private static ValueTask<FluidValue> Union(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        SetOp(input, args, ctx, union: true);

    private static ValueTask<FluidValue> Intersect(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        SetOp(input, args, ctx, union: false);

    private static async ValueTask<FluidValue> Complement(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        // complement：input 中不在 args 集合里的元素
        var items = await ToStringListAsync(input, ctx);
        var others = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i++)
        {
            others.UnionWith(await ToStringListAsync(args.At(i), ctx));
        }
        return FluidValue.Create(items.Where(x => !others.Contains(x)).ToList(), ctx.Options);
    }

    private static async ValueTask<FluidValue> SetOp(
        FluidValue input, FilterArguments args, TemplateContext ctx, bool union)
    {
        var items = await ToStringListAsync(input, ctx);
        var others = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            others.AddRange(await ToStringListAsync(args.At(i), ctx));
        }
        List<string> result;
        if (union)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            result = [];
            foreach (var x in items.Concat(others))
            {
                if (seen.Add(x))
                {
                    result.Add(x);
                }
            }
        }
        else
        {
            var otherSet = new HashSet<string>(others, StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            result = [];
            foreach (var x in items)
            {
                if (otherSet.Contains(x) && seen.Add(x))
                {
                    result.Add(x);
                }
            }
        }
        return FluidValue.Create(result, ctx.Options);
    }

    // ---- 序列/分组族 ----

    /// <summary>
    /// group KEY：按成员值分组（Hugo .GroupBy 语义）。Liquid 无对象字面量，
    /// 返回**二元组列表** [key, items]（每项两个元素），组序 = 首现顺序。
    /// 例：{{ pages | group: 'section' }} → [['posts', [...]], ['about', [...]]]
    /// </summary>
    private static async ValueTask<FluidValue> Group(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var key = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        var items = await ToObjectListAsync(input, ctx);
        var groups = new List<(string Key, List<object?> Items)>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var member = await MemberOfAsync(ctx, item, key);
            var k = member?.ToString() ?? "";
            if (!index.TryGetValue(k, out var slot))
            {
                slot = groups.Count;
                index[k] = slot;
                groups.Add((k, []));
            }
            groups[slot].Items.Add(item);
        }
        // 二元组形态：List<List<object?>>，每组 [key, items]
        var result = groups.Select(g => (object?)new List<object?> { g.Key, g.Items }).ToList();
        return FluidValue.Create(result, ctx.Options);
    }

    /// <summary>
    /// apply 'filter'：对集合每个元素应用指定名的过滤器（Hugo apply 语义）。
    /// 过滤器名经 TemplateOptions.Filters 解析——已注册的任意过滤器可用。
    /// **额外参数转发**（Hugo apply SLICE FUNCTION PARAM... 语义）：args.At(1)
    /// 之后的参数原样传给目标过滤器（2026-10-21 审计修复：此前传
    /// FilterArguments.Empty，额外参数全部丢弃）
    /// </summary>
    private static async ValueTask<FluidValue> Apply(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var filterName = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        if (filterName.Length == 0 || !ctx.Options.Filters.TryGetValue(filterName, out var filter))
        {
            return input;
        }
        // 收集额外参数（args.At(1) 之后的位置参数 + 全部命名参数），
        // 经 FilterArguments.Add 逐个构建（FilterArguments 无接受
        // List<FluidValue> 的构造函数，只有 FluidValue[] 与 Add 方法）
        var forwarded = FilterArguments.Empty;
        for (var i = 1; i < args.Count; i++)
        {
            forwarded = forwarded.Add(args.At(i));
        }
        foreach (var name in args.Names)
        {
            forwarded = forwarded.Add(name, args[name]);
        }
        var items = await ToObjectListAsync(input, ctx);
        var result = new List<object?>(items.Count);
        foreach (var item in items)
        {
            var value = FluidValue.Create(item, ctx.Options);
            var transformed = await filter(value, forwarded, ctx);
            result.Add(transformed.ToObjectValue(ctx));
        }
        return FluidValue.Create(result, ctx.Options);
    }

    /// <summary>
    /// seq：整数序列（Hugo seq 语义）。输入 = 末值；first 命名实参 = 首值
    /// （缺省 1）；step 命名实参 = 步长（缺省 1，负值倒序）
    /// </summary>
    private static ValueTask<FluidValue> Seq(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var last = (int)ToNumber(input, ctx);
        var first = args.HasNamed("first") ? (int)ToNumber(args["first"], ctx) : 1;
        var step = args.HasNamed("step") ? (int)ToNumber(args["step"], ctx) : 1;
        if (step == 0)
        {
            step = 1;
        }
        var result = new List<object?>();
        if (step > 0)
        {
            for (var v = first; v <= last; v += step)
            {
                result.Add(v);
            }
        }
        else
        {
            for (var v = first; v >= last; v += step)
            {
                result.Add(v);
            }
        }
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>shuffle：随机乱序（Random.Shared，AOT 安全；测试经种子不可复现，属预期）</summary>
    private static async ValueTask<FluidValue> Shuffle(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var items = await ToObjectListAsync(input, ctx);
        Random.Shared.Shuffle(CollectionsMarshal.AsSpan(items));
        return FluidValue.Create(items, ctx.Options);
    }

    /// <summary>对象列表化（字符串 → 单元素；集合 → 元素表；标量 → 单元素）</summary>
    private static async ValueTask<List<object?>> ToObjectListAsync(FluidValue value, TemplateContext ctx)
    {
        if (value.IsNil())
        {
            return [];
        }
        var list = new List<object?>();
        await foreach (var item in value.EnumerateAsync(ctx))
        {
            list.Add(item.IsNil() ? null : item.ToObjectValue(ctx));
        }
        return list;
    }

    /// <summary>
    /// 取对象的成员值：经**当前上下文**的成员访问策略（Flint 策略，
    /// snake_case 可命中；不用 TemplateOptions.Default——丢了 snake 映射）。
    /// **await 而非 GetResult**（2026-10-21 审计修复：同步阻塞在
    /// Parallel.ForEachAsync 下有线程池饥饿风险）
    /// </summary>
    private static async ValueTask<object?> MemberOfAsync(TemplateContext ctx, object? item, string memberName)
    {
        if (item is null || memberName.Length == 0)
        {
            return null;
        }
        var accessor = ctx.Options.MemberAccessStrategy.GetAccessor(
            item.GetType(), memberName, ctx.ModelNamesComparer);
        if (accessor is null)
        {
            return null;
        }
        var value = await accessor.GetAsync(item, memberName, ctx);
        return value.IsNil() ? null : value.ToObjectValue(ctx);
    }

    // ---- path 族 ----

    /// <summary>path.Base：末段（含扩展名）</summary>
    private static ValueTask<FluidValue> PathBase(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(Path.GetFileName(ToString(input, ctx).Replace('\\', '/')), ctx.Options));

    /// <summary>path.Dir：目录部分（不含末段；根级返回 "."）</summary>
    private static ValueTask<FluidValue> PathDir(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var path = ToString(input, ctx).Replace('\\', '/').TrimEnd('/');
        var slash = path.LastIndexOf('/');
        return new(FluidValue.Create(slash < 0 ? "." : slash == 0 ? "/" : path[..slash], ctx.Options));
    }

    /// <summary>path.Ext：扩展名（含点；无扩展名为空串）</summary>
    private static ValueTask<FluidValue> PathExt(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(Path.GetExtension(ToString(input, ctx).Replace('\\', '/')), ctx.Options));

    /// <summary>path.Join：多段拼接（实参为段；空段跳过）。
    /// **保留相对性**（Hugo path.Join 委托 Go path.Join 语义）：首段以 / 开头
    /// 时产物带 / 前缀，否则产物为相对路径（2026-10-21 审计修复：此前无条件
    /// 前置 /，把 Hugo 的相对路径输出变成绝对路径）</summary>
    private static ValueTask<FluidValue> PathJoin(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var parts = new List<string> { ToString(input, ctx) };
        for (var i = 0; i < args.Count; i++)
        {
            var part = ToString(args.At(i), ctx);
            if (part.Length > 0)
            {
                parts.Add(part);
            }
        }
        // 手工拼接（Path.Combine 在 Windows 上产反斜杠，与模板的可预期形态不符）
        var joined = string.Join('/', parts.Select(p => p.Trim('/', '\\')));
        if (joined.Length == 0)
        {
            return new(FluidValue.Create("/", ctx.Options));
        }
        // 首段带 / 时保留绝对路径形态，否则相对路径（对齐 Go path.Join）
        var isAbsolute = parts[0].StartsWith('/');
        return new(FluidValue.Create(isAbsolute ? "/" + joined : joined, ctx.Options));
    }

    /// <summary>path.Split：返回 (dir, file) 二元组（Liquid 经二元索引消费）</summary>
    private static ValueTask<FluidValue> PathSplit(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var path = ToString(input, ctx).Replace('\\', '/');
        var slash = path.LastIndexOf('/');
        var dir = slash < 0 ? "" : slash == 0 ? "/" : path[..slash];
        var file = slash < 0 ? path : path[(slash + 1)..];
        return new(FluidValue.Create(new List<string> { dir, file }, ctx.Options));
    }

    // ---- 正则族（Hugo findRE/replaceRE；用户 pattern 运行期构造，
    //      [GeneratedRegex] 只覆盖固定 pattern 故此处用 Regex 非 source-gen，
    //      NativeAOT 下对不可静态分析的 pattern 有裁剪风险——与 VYaml 配置
    //      解析路径同口径文件级 pragma 抑制，pattern 来自模板作者（可信源））----

    /// <summary>findRE：返回输入中匹配给定 pattern 的全部子串（Hugo 语义：
    /// 无匹配返回空数组——模板经 size/for 消费）</summary>
    private static ValueTask<FluidValue> FindRe(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var pattern = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        var text = ToString(input, ctx);
        if (pattern.Length == 0 || text.Length == 0)
        {
            return new(FluidValue.Create(new List<string>(), ctx.Options));
        }
        try
        {
            var matches = System.Text.RegularExpressions.Regex.Matches(
                    text, pattern, System.Text.RegularExpressions.RegexOptions.None,
                    BuiltinTemplateFunctions.UserPatternRegexTimeout)
                .Select(m => m.Value).ToList();
            return new(FluidValue.Create(matches, ctx.Options));
        }
        catch (System.Text.RegularExpressions.RegexParseException)
        {
            // 坏 pattern 返回空（与 Hugo 的宽容度对齐；不中断渲染）
            return new(FluidValue.Create(new List<string>(), ctx.Options));
        }
    }

    /// <summary>replaceRE：把匹配 pattern 的子串替换为 replacement（$1 分组引用）</summary>
    private static ValueTask<FluidValue> ReplaceRe(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var pattern = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        var replacement = args.Count > 1 ? ToString(args.At(1), ctx) : "";
        var text = ToString(input, ctx);
        if (pattern.Length == 0)
        {
            return new(FluidValue.Create(text, ctx.Options));
        }
        try
        {
            return new(FluidValue.Create(
                System.Text.RegularExpressions.Regex.Replace(text, pattern, replacement,
                    System.Text.RegularExpressions.RegexOptions.None,
                    BuiltinTemplateFunctions.UserPatternRegexTimeout), ctx.Options));
        }
        catch (System.Text.RegularExpressions.RegexParseException)
        {
            return new(FluidValue.Create(text, ctx.Options));
        }
    }

    // ---- i18n ----

    private static ValueTask<FluidValue> I18n(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        // {{ "key" | i18n }}：经 AmbientValues 取站点翻译表，缺键返回空串
        // （对齐 Hugo i18n 语义）
        var key = ToString(input, ctx);
        if (ctx.AmbientValues.TryGetValue(TranslationsKey, out var table) &&
            table is IReadOnlyDictionary<string, string> translations &&
            translations.TryGetValue(key, out var text))
        {
            return new(FluidValue.Create(text, ctx.Options));
        }
        return new(FluidValue.Create("", ctx.Options));
    }

    // ---- 分页（Hugo .Paginate 的 Liquid 等价）----

    /// <summary>
    /// paginate：标记当前列表页被模板分页（Hugo .Paginate 语义）。
    /// {{ pages | paginate: 10 }}：登记到 BuildRenderState，使 SiteBuilder
    /// 的 /page/N/ 产出逻辑能检测到 Fluid 站点也调用了分页。
    /// **返回输入不变**——分页器已由 PageContext.Paginator 预绑，
    /// 过滤器只做追踪登记（2026-10-21 补 Fluid 侧追踪，修复纯 Fluid
    /// 站点 /page/N/ 永不产出的功能缺口）
    /// </summary>
    private static async ValueTask<FluidValue> Paginate(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        // 经 AmbientValues 取当前页面的**列表根** RelPermalink（CreateFluidContext 设置）：
        // 第 N 页带 /page/N/ 后缀的路径与产出端查询 key 不一致，必须用列表根
        var relPermalink = ctx.AmbientValues.TryGetValue(CurrentPageBaseRelPermalinkKey, out var v) && v is string s
            ? s
            : ctx.AmbientValues.TryGetValue(CurrentPageRelPermalinkKey, out var v2) && v2 is string s2
                ? s2
                : null;
        if (!string.IsNullOrEmpty(relPermalink))
        {
            Flint.Core.Site.BuildRenderStateAccess.NotePaginateInvoked(relPermalink);
            // 显式集合与页大小：输入是页面集合，args.At(0) 是页大小。
            // **await 枚举**（2026-10-21：此前 ToObjectListSync 用 GetResult
            // 同步阻塞，在 Parallel.ForEachAsync 下有线程池饥饿风险）
            var items = await ToPageContextListAsync(input, ctx);
            var size = args.Count > 0 ? (int)ToNumber(args.At(0), ctx) : 0;
            Flint.Core.Site.BuildRenderStateAccess.NotePaginateCollection(relPermalink, items, size);
        }
        return input;
    }

    /// <summary>AmbientValues 键：当前页面的 RelPermalink（paginate 过滤器用）</summary>
    internal const string CurrentPageRelPermalinkKey = "__flint_fluid_current_page_rel";

    /// <summary>当前页的列表根 RelPermalink（分页页去掉 /page/N/；paginate 登记用）</summary>
    internal const string CurrentPageBaseRelPermalinkKey = "__flint_fluid_current_page_base_rel";

    /// <summary>AmbientValues 键：站点上下文（related 过滤器取 regular_pages 候选集）</summary>
    internal const string SiteKey = "__flint_fluid_site";

    /// <summary>异步 PageContext 列表化（paginate 过滤器用，替代 sync-over-async）</summary>
    private static async ValueTask<List<Flint.Core.Abstractions.PageContext>> ToPageContextListAsync(FluidValue value, TemplateContext ctx)
    {
        var result = new List<Flint.Core.Abstractions.PageContext>();
        if (value.IsNil())
        {
            return result;
        }
        if (value.ToObjectValue(ctx) is Flint.Core.Abstractions.PageContext single)
        {
            result.Add(single);
            return result;
        }
        // 枚举集合元素（await 异步枚举，不用 GetResult 同步阻塞）
        await foreach (var item in value.EnumerateAsync(ctx))
        {
            if (!item.IsNil() && item.ToObjectValue(ctx) is Flint.Core.Abstractions.PageContext page)
            {
                result.Add(page);
            }
        }
        return result;
    }

    // ---- Hugo 高频文本/集合过滤器（2026-10-21 补齐）----

    /// <summary>trim_prefix：去掉前缀（Hugo strings.TrimPrefix）</summary>
    private static ValueTask<FluidValue> TrimPrefix(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var s = ToString(input, ctx);
        var prefix = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        return new(FluidValue.Create(
            prefix.Length > 0 && s.StartsWith(prefix, StringComparison.Ordinal) ? s[prefix.Length..] : s,
            ctx.Options));
    }

    /// <summary>trim_suffix：去掉后缀（Hugo strings.TrimSuffix）</summary>
    private static ValueTask<FluidValue> TrimSuffix(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var s = ToString(input, ctx);
        var suffix = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        return new(FluidValue.Create(
            suffix.Length > 0 && s.EndsWith(suffix, StringComparison.Ordinal) ? s[..^suffix.Length] : s,
            ctx.Options));
    }

    /// <summary>count_words：单词计数（Hugo strings.CountWords）</summary>
    private static ValueTask<FluidValue> CountWords(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var s = ToString(input, ctx).AsSpan();
        var count = 0;
        var inWord = false;
        foreach (var c in s)
        {
            if (char.IsWhiteSpace(c))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                inWord = true;
                count++;
            }
        }
        return new(FluidValue.Create(count, ctx.Options));
    }

    /// <summary>count_runes：字符计数（Hugo strings.CountRunes）</summary>
    private static ValueTask<FluidValue> CountRunes(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(ToString(input, ctx).Length, ctx.Options));

    /// <summary>chomp：去掉末尾换行（Hugo strings.Chomp）</summary>
    private static ValueTask<FluidValue> Chomp(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var s = ToString(input, ctx);
        return new(FluidValue.Create(s.TrimEnd('\r', '\n'), ctx.Options));
    }

    /// <summary>first_upper：首字母大写（Hugo strings.FirstUpper）</summary>
    private static ValueTask<FluidValue> FirstUpper(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var s = ToString(input, ctx);
        return new(FluidValue.Create(s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s, ctx.Options));
    }

    /// <summary>contains：字符串包含判定（Hugo strings.Contains；Liquid 的 in 是 for 关键字）</summary>
    private static ValueTask<FluidValue> Contains(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var s = ToString(input, ctx);
        var sub = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        return new(FluidValue.Create(sub.Length > 0 && s.Contains(sub, StringComparison.Ordinal), ctx.Options));
    }

    /// <summary>in_str：Hugo in 语义（substring in string；Liquid 的 in 是 for 关键字不可用作过滤器）</summary>
    private static ValueTask<FluidValue> InStr(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var sub = ToString(input, ctx);
        var s = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        return new(FluidValue.Create(sub.Length > 0 && s.Contains(sub, StringComparison.Ordinal), ctx.Options));
    }

    /// <summary>repeat：重复字符串 N 次（Hugo strings.Repeat）</summary>
    private static ValueTask<FluidValue> Repeat(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var s = ToString(input, ctx);
        var n = args.Count > 0 ? (int)ToNumber(args.At(0), ctx) : 0;
        return new(FluidValue.Create(n > 0 && s.Length > 0 ? string.Concat(System.Linq.Enumerable.Repeat(s, n)) : "", ctx.Options));
    }

    /// <summary>html_unescape：HTML 实体反转义（Hugo htmlUnescape）</summary>
    private static ValueTask<FluidValue> HtmlUnescape(FluidValue input, FilterArguments args, TemplateContext ctx) =>
        new(FluidValue.Create(System.Net.WebUtility.HtmlDecode(ToString(input, ctx)), ctx.Options));

    // ---- Hugo urls/collections/compare 过滤器（2026-10-21 补齐）----

    /// <summary>ref/relref：内容路径解析为站内 URL（Hugo urls.Ref/RelRef；
    /// Flint 无内容引用解析器，与 Scriban 侧同口径的简化形态：路径规范化）</summary>
    private static ValueTask<FluidValue> Ref(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var path = ToString(input, ctx);
        return new(FluidValue.Create("/" + path.TrimStart('/'), ctx.Options));
    }

    /// <summary>merge：合并多个字典（Hugo merge；后写的键不覆盖先写的——
    /// 与 Scriban 侧 MergeDicts 同语义：从最后一个参数往前合并，先到先得）</summary>
    private static ValueTask<FluidValue> Merge(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        // 从最后一个位置参数往前合并（先到先得，与 Scriban MergeDicts 一致）
        for (var i = args.Count - 1; i >= 0; i--)
        {
            if (args.At(i).ToObjectValue(ctx) is IDictionary<string, object?> dict)
            {
                foreach (var (key, value) in dict)
                {
                    result.TryAdd(key, value);
                }
            }
        }
        // 输入也参与合并（最低优先级）
        if (input.ToObjectValue(ctx) is IDictionary<string, object?> inputDict)
        {
            foreach (var (key, value) in inputDict)
            {
                result.TryAdd(key, value);
            }
        }
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>symdiff：对称差集（Hugo collections.SymDiff；两个集合中不交集的部分）</summary>
    private static async ValueTask<FluidValue> SymDiff(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var a = await ToStringListAsync(input, ctx);
        var b = args.Count > 0 ? await ToStringListAsync(args.At(0), ctx) : [];
        var setB = new HashSet<string>(b, StringComparer.Ordinal);
        var setA = new HashSet<string>(a, StringComparer.Ordinal);
        var result = a.Where(x => !setB.Contains(x)).ToList();
        result.AddRange(b.Where(x => !setA.Contains(x)));
        return FluidValue.Create(result, ctx.Options);
    }

    /// <summary>cond：三元条件（Hugo compare.Conditional；{{ true | cond: 'yes', 'no' }}）</summary>
    private static ValueTask<FluidValue> Cond(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var condition = input.ToBooleanValue(ctx);
        var trueVal = args.Count > 0 ? args.At(0) : FluidValue.Create("", ctx.Options);
        var falseVal = args.Count > 1 ? args.At(1) : FluidValue.Create("", ctx.Options);
        return new(condition ? trueVal : falseVal);
    }

    /// <summary>
    /// param：单参数查找（Hugo .Param 语义：页面参数未命中时回落站点参数）。
    /// {{ 'author' | param }}：经 AmbientValues 的页面/站点 params 查找
    /// （2026-10-21 补齐，Scriban 侧有 paramLookup 实现）
    /// </summary>
    private static ValueTask<FluidValue> Param(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var key = ToString(input, ctx);
        if (key.Length == 0)
        {
            return new(FluidValue.Create("", ctx.Options));
        }
        // 经 AmbientValues 取页面/站点 params（CreateFluidContext 设置）
        if (ctx.AmbientValues.TryGetValue(PageParamsKey, out var pp) &&
            pp is IReadOnlyDictionary<string, object> pageParams &&
            pageParams.TryGetValue(key, out var pageVal) && pageVal is not null)
        {
            return new(FluidValue.Create(pageVal, ctx.Options));
        }
        if (ctx.AmbientValues.TryGetValue(SiteParamsKey, out var sp) &&
            sp is IReadOnlyDictionary<string, object> siteParams &&
            siteParams.TryGetValue(key, out var siteVal) && siteVal is not null)
        {
            return new(FluidValue.Create(siteVal, ctx.Options));
        }
        return new(FluidValue.Create("", ctx.Options));
    }

    /// <summary>AmbientValues 键：页面 params（param 过滤器用）</summary>
    internal const string PageParamsKey = "__flint_fluid_page_params";

    /// <summary>AmbientValues 键：站点 params（param 过滤器用）</summary>
    internal const string SiteParamsKey = "__flint_fluid_site_params";

    // ---- where 运算符包装 ----

    /// <summary>Hugo 已知的 where 运算符</summary>
    private static readonly HashSet<string> WhereOperators = new(StringComparer.Ordinal)
    {
        "=", "==", "!=", "<>", ">", ">=", "<", "<=", "in", "not in", "intersect", "like"
    };

    /// <summary>
    /// where 包装：三参形态（where COLLECTION "member" OP "target"）按 Hugo
    /// 运算符语义求值；两参及以下委托 Fluid 内置 where（2026-10-21）
    /// </summary>
    private async ValueTask<FluidValue> Where(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        // 三参 + 已知运算符 → Hugo 语义
        if (args.Count == 3 && WhereOperators.Contains(ToString(args.At(1), ctx)))
        {
            var memberName = ToString(args.At(0), ctx);
            var op = ToString(args.At(1), ctx);
            var target = ToString(args.At(2), ctx);
            var items = await ToObjectListAsync(input, ctx);
            var result = new List<object?>();
            foreach (var item in items)
            {
                var member = await MemberOfAsync(ctx, item, memberName);
                var memberStr = member?.ToString() ?? "";
                if (EvaluateWhereOperator(memberStr, op, target))
                {
                    result.Add(item);
                }
            }
            return FluidValue.Create(result, ctx.Options);
        }

        // 非三参运算符形态：委托 Fluid 内置 where（两参相等 / 一参真值），
        // 2026-10-22 起委托真实存在（注册时捕获）；捕获失败（理论仅当
        // Fluid 改名内置 where）才退化为两参相等比较
        if (_builtinWhere is not null)
        {
            return await _builtinWhere(input, args, ctx);
        }

        // 兜底：两参相等比较（一参无内置可委托时不过滤，与 Shopify 语义
        // 的差异由 FluidHugoWhereTests 锁定）
        if (args.Count >= 2)
        {
            var memberName = ToString(args.At(0), ctx);
            var target = ToString(args.At(1), ctx);
            var items = await ToObjectListAsync(input, ctx);
            var result = new List<object?>();
            foreach (var item in items)
            {
                var member = await MemberOfAsync(ctx, item, memberName);
                if ((member?.ToString() ?? "") == target)
                {
                    result.Add(item);
                }
            }
            return FluidValue.Create(result, ctx.Options);
        }

        return input;
    }

    /// <summary>求值 where 运算符（Hugo 语义：数值优先，回退字符串比较）</summary>
    private static bool EvaluateWhereOperator(string member, string op, string target)
    {
        // 数值比较优先（word_count 等数值成员的 where > 应做数值比较）
        if (double.TryParse(member, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var m) &&
            double.TryParse(target, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var t))
        {
            return op switch
            {
                "=" or "==" => m == t,
                "!=" or "<>" => m != t,
                ">" => m > t,
                ">=" => m >= t,
                "<" => m < t,
                "<=" => m <= t,
                _ => m == t
            };
        }
        return op switch
        {
            "=" or "==" => member == target,
            "!=" or "<>" => member != target,
            ">" => string.CompareOrdinal(member, target) > 0,
            ">=" => string.CompareOrdinal(member, target) >= 0,
            "<" => string.CompareOrdinal(member, target) < 0,
            "<=" => string.CompareOrdinal(member, target) <= 0,
            "in" => target.Contains(member, StringComparison.Ordinal),
            "not in" => !target.Contains(member, StringComparison.Ordinal),
            "like" => member.Contains(target, StringComparison.OrdinalIgnoreCase),
            "intersect" => member.Split(',').Any(x => target.Split(',').Any(y => x.Trim() == y.Trim())),
            _ => member == target
        };
    }

    // ---- 转换辅助 ----

    private static string ToString(FluidValue value, TemplateContext ctx) =>
        value.IsNil() ? "" : value.ToStringValue(ctx);

    private static double ToNumber(FluidValue value, TemplateContext ctx) =>
        (double)value.ToNumberValue(ctx);

    private static async ValueTask<List<string>> ToStringListAsync(FluidValue value, TemplateContext ctx)
    {
        if (value.IsNil())
        {
            return [];
        }
        if (value.ToObjectValue(ctx) is string s)
        {
            return [s];
        }
        var list = new List<string>();
        await foreach (var item in value.EnumerateAsync(ctx))
        {
            list.Add(item.IsNil() ? "" : item.ToStringValue(ctx));
        }
        return list;
    }
}
