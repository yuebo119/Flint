// Flint 静态站点生成器
// Liquid 版 resources 命名空间（FLUID-MIGRATION-PLAN P4-3 全量）：
// Hugo 的 resources.Get/Match/ByType/Concat/Copy/Fingerprint/FromString/
// Minify 与 css.Sass/css.Build/js.Build（P4-4）经 Liquid 过滤器形态暴露。
// 变换核心走 TemplateAssetTransforms 服务（与 Scriban 侧单一事实源），
// 产物经渲染器 GeneratedResources 收集后由 SiteBuilder 输出阶段写盘。
//
// 过滤器形态（Liquid 惯用法，Hugo 命名空间函数的等价）：
//   {{ 'css/main.scss' | resource }}            → resources.Get
//   {{ 'css/*.css' | resources_match }}         → resources.Match
//   {{ 'css' | resources_by_type }}             → resources.ByType
//   {{ $a | resource_concat: $b, target: 'x.css' }}   → resources.Concat
//   {{ $r | resource_copy: 'other.css' }}       → resources.Copy
//   {{ $r | resource_fingerprint }}             → resources.Fingerprint
//   {{ 'name' | resource_from_string: '内容' }} → resources.FromString
//   {{ $r | resource_minify }}                  → resources.Minify
//   {{ $r | css_sass }} / {{ $r | css_build }} / {{ $r | js_build }}

using System.Collections.Concurrent;
using Fluid;
using Fluid.Values;

namespace Flint.Core.Templates;

/// <summary>
/// Liquid 资源与资产变换过滤器。资源提供者为 null 时只读类返回空；
/// 产物型变换（Concat/Fingerprint/Sass/Build 等）总是可用（内容内联或
/// 提供者读取），结果登记进渲染器的 GeneratedResources
/// </summary>
internal static class FluidResourceFilters
{
    /// <summary>AmbientValues 键：站点 baseURL（变换产物 RelPermalink 用）</summary>
    internal const string BaseUrlKey = "__flint_fluid_resource_base_url";

    /// <summary>AmbientValues 键：产物收集队列（渲染器实例的 ConcurrentQueue）</summary>
    internal const string GeneratedKey = "__flint_fluid_generated";

    /// <summary>注册资源与资产变换过滤器（渲染器构造时调用；provider 可为 null）</summary>
    public static void Register(FilterCollection filters, ITemplateResourceProvider? provider)
    {
        // ---- 只读档 ----
        filters.AddFilter("resource", (input, args, ctx) => Get(input, args, ctx, provider));
        filters.AddFilter("resources_get", (input, args, ctx) => Get(input, args, ctx, provider));
        filters.AddFilter("resources_match", (input, args, ctx) => Match(input, args, ctx, provider));
        filters.AddFilter("resources_by_type", (input, args, ctx) => ByType(input, args, ctx, provider));
        filters.AddFilter("resources_bytype", (input, args, ctx) => ByType(input, args, ctx, provider));

        // ---- 产物型（P4-3 全量）----
        filters.AddFilter("resource_concat", Concat);
        filters.AddFilter("resources_concat", Concat);
        filters.AddFilter("resource_copy", Copy);
        filters.AddFilter("resources_copy", Copy);
        filters.AddFilter("resource_fingerprint", Fingerprint);
        filters.AddFilter("resources_fingerprint", Fingerprint);
        filters.AddFilter("resource_from_string", FromString);
        filters.AddFilter("resources_from_string", FromString);
        filters.AddFilter("resource_minify", Minify);

        // ---- 资产变换（P4-4 服务化）----
        filters.AddFilter("css_sass", CssSass);
        filters.AddFilter("sass", CssSass);
        filters.AddFilter("to_css", CssSass);
        filters.AddFilter("css_build", CssBuild);
        filters.AddFilter("js_build", JsBuild);

        // ---- QR（Hugo images.QR 的 Liquid 形态；生成核心与 Scriban 侧共用）----
        filters.AddFilter("qr", Qr);
        filters.AddFilter("images_qr", Qr);

        // ---- 图像几何变换（真像素处理，TemplateAssetTransforms 单一事实源；
        //      与 Scriban 侧登记直通有意分流——Liquid 新站点产物尺寸真实）----
        foreach (var op in ImageOpNames)
        {
            var opName = op;
            filters.AddFilter(opName, (input, args, ctx) => ImageOp(input, args, ctx, provider, opName));
            filters.AddFilter("resource_" + opName,
                (input, args, ctx) => ImageOp(input, args, ctx, provider, opName));
            filters.AddFilter("resources_" + opName,
                (input, args, ctx) => ImageOp(input, args, ctx, provider, opName));
        }

        // ---- srcset：一键响应式图像（Hugo 无对应；11ty 靠 image 插件异步缓存）----
        filters.AddFilter("srcset", (input, args, ctx) => Srcset(input, args, ctx, provider));
    }

    /// <summary>图像几何变换名（CA1861：数组提字段）</summary>
    private static readonly string[] ImageOpNames = ["resize", "fit", "fill", "crop"];

    /// <summary>srcset 默认宽度阶梯（构建期响应式管线同款）</summary>
    private static readonly int[] SrcsetDefaultWidths = [320, 640, 768, 1024, 1280, 1920];

    /// <summary>
    /// {{ img | resize: '300x200 webp' }}（fit/fill/crop 同型）：
    /// 真像素变换（等比/contain/cover/中心裁剪），产物内容指纹命名并登记落盘
    /// </summary>
    private static ValueTask<FluidValue> ImageOp(
        FluidValue input, FilterArguments args, TemplateContext ctx,
        ITemplateResourceProvider? provider, string opName)
    {
        var resource = ToResource(input, ctx);
        if (resource is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        var spec = args.Count > 0 ? ToString(args.At(0), ctx) : null;
        var result = TemplateAssetTransforms.TransformImage(
            resource, opName, spec, BaseUrlOf(ctx), path => provider?.ReadBytes(path));
        if (result is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>
    /// {{ img | srcset: '480,800,1200', sizes: '(max-width:768px) 100vw, 50vw', alt: '描述' }}：
    /// 直出完整 <c>&lt;img src srcset sizes alt&gt;</c>。宽度档位过滤到不超过原图宽
    ///（放大变体浪费带宽）；SVG 直出原图 img。src 用原图（回退形态）
    /// </summary>
    private static ValueTask<FluidValue> Srcset(
        FluidValue input, FilterArguments args, TemplateContext ctx,
        ITemplateResourceProvider? provider)
    {
        var resource = ToResource(input, ctx);
        if (resource is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        Register(ctx, resource);

        // 文本图像（svg）：无像素档位，直出 img
        if (resource.Content.Length > 0)
        {
            var fallback = RenderImg(resource.RelPermalink, [], null, Named(args, ctx, "alt"));
            return new(FluidValue.Create(fallback, ctx.Options));
        }

        var probed = TemplateAssetTransforms.ProbeImageSize(resource, path => provider?.ReadBytes(path));
        if (probed is null)
        {
            var fallback = RenderImg(resource.RelPermalink, [], null, Named(args, ctx, "alt"));
            return new(FluidValue.Create(fallback, ctx.Options));
        }
        var origW = probed.Value.Width;

        // 宽度档位：参数（逗号分隔）或默认阶梯；过滤超原图宽与去重
        var widthsArg = Named(args, ctx, "widths") ?? (args.Count > 0 && !args.At(0).IsNil()
            ? ToString(args.At(0), ctx)
            : null);
        var widths = (widthsArg is { Length: > 0 } widthsToken
                ? widthsToken.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => int.TryParse(s.Trim(), out var n) ? n : 0).Where(n => n > 0)
                : SrcsetDefaultWidths)
            .Where(n => n <= origW)
            .Distinct()
            .OrderBy(n => n)
            .ToList();
        if (widths.Count == 0)
        {
            widths = [origW];
        }

        var entries = new List<(string Url, int W)>(widths.Count);
        foreach (var w in widths)
        {
            var variant = TemplateAssetTransforms.TransformImage(
                resource, "resize", w + "x", BaseUrlOf(ctx), path => provider?.ReadBytes(path));
            if (variant is not null)
            {
                Register(ctx, variant);
                entries.Add((variant.RelPermalink, variant.Width > 0 ? variant.Width : w));
            }
        }
        var html = RenderImg(resource.RelPermalink, entries, Named(args, ctx, "sizes"), Named(args, ctx, "alt"));
        return new(FluidValue.Create(html, ctx.Options));
    }

    /// <summary>&lt;img&gt; 属性拼装（srcset/sizes/alt 可选；lazy + async 解码内置）。
    /// 属性值统一走 <see cref="HtmlAttributeEncoder"/>（B0.4：src/srcset/sizes/alt
    /// 含 &lt;&gt;\"'&amp; 时被编码，杜绝 " onerror= 之类的属性逃逸）</summary>
    private static string RenderImg(string src, List<(string Url, int W)> entries, string? sizes, string? alt)
    {
        var sb = new System.Text.StringBuilder("<img src=\"").Append(HtmlAttributeEncoder.Encode(src)).Append('"');
        if (entries.Count > 0)
        {
            sb.Append(" srcset=\"");
            for (var i = 0; i < entries.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }
                sb.Append(HtmlAttributeEncoder.Encode(entries[i].Url)).Append(' ').Append(entries[i].W).Append('w');
            }
            sb.Append('"');
        }
        if (!string.IsNullOrEmpty(sizes))
        {
            sb.Append(" sizes=\"").Append(HtmlAttributeEncoder.Encode(sizes)).Append('"');
        }
        if (!string.IsNullOrEmpty(alt))
        {
            sb.Append(" alt=\"").Append(HtmlAttributeEncoder.Encode(alt)).Append('"');
        }
        sb.Append(" loading=\"lazy\" decoding=\"async\">");
        return sb.ToString();
    }

    /// <summary>命名参数取值（多形态名），未给返回 null</summary>
    private static string? Named(FilterArguments args, TemplateContext ctx, params string[] names)
    {
        foreach (var n in names)
        {
            var v = args[n];
            if (!v.IsNil())
            {
                return ToString(v, ctx);
            }
        }
        return null;
    }

    /// <summary>
    /// {{ '文本' | qr }} / {{ '文本' | qr: 8, level: 'high', fg_color: '#111', bg_color: '#eee' }}：
    /// Hugo images.QR（v0.141+）的 Liquid 过滤器形态，产出 SVG 资源。
    /// 生成走 CreateQrResource（与 Scriban 侧 images.QR 同一事实源）
    /// </summary>
    private static ValueTask<FluidValue> Qr(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var text = ToString(input, ctx);
        var scale = 4;
        var level = "medium";
        var targetDir = "";
        var fg = "#000000";
        var bg = "#ffffff";
        // 位置参数 0 是 scale；其余走命名参数（snake 与 camel 双形态）
        string? Named(params string[] names)
        {
            foreach (var n in names)
            {
                var v = args[n];
                if (!v.IsNil())
                {
                    return ToString(v, ctx);
                }
            }
            return null;
        }
        if (args.Count > 0 && !args.At(0).IsNil() &&
            int.TryParse(ToString(args.At(0), ctx), out var s0))
        {
            scale = s0;
        }
        if (int.TryParse(Named("scale"), out var sn))
        {
            scale = sn;
        }
        level = Named("level") ?? level;
        targetDir = Named("target_dir", "targetDir") ?? "";
        fg = Named("fg_color", "fgColor") ?? fg;
        bg = Named("bg_color", "bgColor") ?? bg;
        var result = BuiltinTemplateFunctions.CreateQrResource(
            text, scale, level, targetDir, fg, bg, BaseUrlOf(ctx));
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    // ---- 只读档 ----

    private static ValueTask<FluidValue> Get(
        FluidValue input, FilterArguments args, TemplateContext ctx, ITemplateResourceProvider? provider)
    {
        if (provider is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        var path = ToString(input, ctx);
        var resource = provider.Get(path);
        return new(FluidValue.Create(resource, ctx.Options));
    }

    private static ValueTask<FluidValue> Match(
        FluidValue input, FilterArguments args, TemplateContext ctx, ITemplateResourceProvider? provider)
    {
        if (provider is null)
        {
            return new(FluidValue.Create(new List<TemplateResource>(), ctx.Options));
        }
        return new(FluidValue.Create(provider.Match(ToString(input, ctx)), ctx.Options));
    }

    private static ValueTask<FluidValue> ByType(
        FluidValue input, FilterArguments args, TemplateContext ctx, ITemplateResourceProvider? provider)
    {
        if (provider is null)
        {
            return new(FluidValue.Create(new List<TemplateResource>(), ctx.Options));
        }
        return new(FluidValue.Create(provider.ByType(ToString(input, ctx)), ctx.Options));
    }

    // ---- 产物型 ----

    /// <summary>{{ $a | resource_concat: $b, target: 'x.css' }}：拼接多资源。
    /// 实参形态：位置实参为待拼接资源（或路径字符串），target 命名实参为产物名</summary>
    private static ValueTask<FluidValue> Concat(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var baseUrl = BaseUrlOf(ctx);
        var items = new List<TemplateResource>();
        AddResource(items, input, ctx);
        // 位置实参逐个并入（FilterArguments.Count 为位置参数数，命名参数经
        // HasNamed/Item 取——target 即命名实参）
        for (var i = 0; i < args.Count; i++)
        {
            AddResource(items, args.At(i), ctx);
        }
        var target = "bundle.css";
        if (args.HasNamed("target"))
        {
            target = ToString(args["target"], ctx);
        }
        else if (items.Count > 0)
        {
            // 缺省产物名：首个资源的目录 + bundle.css
            var dir = Path.GetDirectoryName(items[0].Name)?.Replace('\\', '/');
            target = string.IsNullOrEmpty(dir) ? "bundle.css" : dir + "/bundle.css";
        }

        var result = TemplateAssetTransforms.Concat(target, items, baseUrl);
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>{{ $r | resource_copy: 'other.css' }}：改名资源</summary>
    private static ValueTask<FluidValue> Copy(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var resource = ToResource(input, ctx);
        if (resource is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        var target = args.Count > 0 ? ToString(args.At(0), ctx) : resource.Name;
        var result = TemplateAssetTransforms.Copy(resource, target, BaseUrlOf(ctx));
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>{{ $r | resource_fingerprint }}：内容哈希进文件名（可指定算法）</summary>
    private static ValueTask<FluidValue> Fingerprint(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var resource = ToResource(input, ctx);
        if (resource is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        var algorithm = args.Count > 0 ? ToString(args.At(0), ctx) : "sha256";
        var result = TemplateAssetTransforms.Fingerprint(resource, algorithm);
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>{{ 'name.css' | resource_from_string: '内容' }}：虚拟资源构造</summary>
    private static ValueTask<FluidValue> FromString(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var name = ToString(input, ctx);
        var content = args.Count > 0 ? ToString(args.At(0), ctx) : "";
        var result = TemplateAssetTransforms.FromString(name, content, BaseUrlOf(ctx));
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>{{ $r | resource_minify }}：按资源类型压缩（css/js）</summary>
    private static ValueTask<FluidValue> Minify(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var resource = ToResource(input, ctx);
        if (resource is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        var content = resource.ResourceType switch
        {
            "css" or "scss" => TemplateAssetTransforms.MinifyCss(resource.Content),
            "js" => TemplateAssetTransforms.MinifyJs(resource.Content),
            _ => resource.Content
        };
        var result = resource.With(content);
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    // ---- 资产变换 ----

    /// <summary>{{ $r | css_sass }}：SCSS 经外部 Dart Sass CLI 编译，产物 .css。
    /// vars 命名实参接受 SCSS 变量前导文本（如 '$primary: #333;'，Liquid 原生
    /// 形态——Hugo 的 dict vars 在 Liquid 不可表达）；target 命名实参指定产物名</summary>
    private static ValueTask<FluidValue> CssSass(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var resource = ToResource(input, ctx) ?? FromPath(input, ctx);
        if (resource is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        var target = args.HasNamed("target") ? ToString(args["target"], ctx) : null;
        var varsPrelude = args.HasNamed("vars") ? ToString(args["vars"], ctx) : null;
        var result = TemplateAssetTransforms.CompileSass(
            resource, BaseUrlOf(ctx), target, varsPrelude: varsPrelude);
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>{{ $r | css_build }}：CSS 构建（内容可选压缩，minify 缺省 true）</summary>
    private static ValueTask<FluidValue> CssBuild(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var resource = ToResource(input, ctx) ?? FromPath(input, ctx);
        if (resource is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        var minify = !args.HasNamed("minify") || ToBool(args["minify"], ctx);
        var result = TemplateAssetTransforms.BuildCss(resource, minify);
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    /// <summary>
    /// {{ $r | js_build }}：ES 打包 + TS 扩展名改写 + 可选压缩。
    /// minify 缺省 false（与 Scriban 侧同口径）；target 命名实参指定产物名；
    /// format: 'esm' 保持 ES 模块形态；params: '<json>' 提供 @params 虚拟模块
    /// </summary>
    private static ValueTask<FluidValue> JsBuild(FluidValue input, FilterArguments args, TemplateContext ctx)
    {
        var resource = ToResource(input, ctx) ?? FromPath(input, ctx);
        if (resource is null)
        {
            return new(FluidValue.Create(null, ctx.Options));
        }
        var minify = args.HasNamed("minify") && ToBool(args["minify"], ctx);
        var target = args.HasNamed("target") ? ToString(args["target"], ctx) : null;
        var esm = string.Equals(
            args.HasNamed("format") ? ToString(args["format"], ctx) : null,
            "esm", StringComparison.OrdinalIgnoreCase);
        var paramsJson = args.HasNamed("params") ? ToString(args["params"], ctx) : null;
        var result = TemplateAssetTransforms.BuildJs(
            resource.Name, resource.Content, BaseUrlOf(ctx),
            resource.SourcePath, target, minify, esm, paramsJson);
        Register(ctx, result);
        return new(FluidValue.Create(result, ctx.Options));
    }

    // ---- 辅助 ----

    /// <summary>实参 → 资源列表元素：资源对象直用；字符串路径经提供者解析
    /// （对齐 Scriban 侧 Concat 的路径实参语义，2026-10-21 审计修复）</summary>
    private static void AddResource(List<TemplateResource> items, FluidValue value, TemplateContext ctx)
    {
        if (value.IsNil())
        {
            return;
        }
        if (value.ToObjectValue(ctx) is TemplateResource direct)
        {
            items.Add(direct);
            return;
        }
        if (value.ToObjectValue(ctx) is IEnumerable<TemplateResource> many)
        {
            items.AddRange(many);
            return;
        }
        // 字符串路径：经 AmbientValues 的提供者解析（无提供者则跳过）
        var path = value.ToStringValue(ctx);
        if (path.Length == 0)
        {
            return;
        }
        if (ctx.AmbientValues.TryGetValue(ProviderKey, out var p) && p is ITemplateResourceProvider provider &&
            provider.Get(path) is { } resolved)
        {
            items.Add(resolved);
        }
    }

    private static TemplateResource? ToResource(FluidValue value, TemplateContext ctx) =>
        value.IsNil() ? null : value.ToObjectValue(ctx) as TemplateResource;

    /// <summary>字符串路径 → 资源（经 AmbientValues 的提供者；无提供者返回 null）</summary>
    private static TemplateResource? FromPath(FluidValue value, TemplateContext ctx)
    {
        if (value.IsNil())
        {
            return null;
        }
        var path = value.ToStringValue(ctx);
        if (path.Length == 0)
        {
            return null;
        }
        return ctx.AmbientValues.TryGetValue(ProviderKey, out var p) && p is ITemplateResourceProvider provider
            ? provider.Get(path)
            : null;
    }

    /// <summary>AmbientValues 键：资源提供者（路径形态过滤器经它解析）</summary>
    internal const string ProviderKey = "__flint_fluid_resource_provider";

    private static string BaseUrlOf(TemplateContext ctx) =>
        ctx.AmbientValues.TryGetValue(BaseUrlKey, out var v) && v is string s && s.Length > 0
            ? s
            : "http://localhost:1313/";

    /// <summary>产物登记：写进渲染器的 GeneratedResources 收集队列（SiteBuilder 输出阶段落盘）</summary>
    private static void Register(TemplateContext ctx, TemplateResource resource)
    {
        if (ctx.AmbientValues.TryGetValue(GeneratedKey, out var q) && q is ConcurrentQueue<TemplateResource> queue)
        {
            queue.Enqueue(resource);
        }
    }

    private static string ToString(FluidValue value, TemplateContext ctx) =>
        value.IsNil() ? "" : value.ToStringValue(ctx);

    private static bool ToBool(FluidValue value, TemplateContext ctx)
    {
        if (value.IsNil())
        {
            return false;
        }
        var obj = value.ToObjectValue(ctx);
        return obj switch
        {
            bool b => b,
            string s => bool.TryParse(s, out var parsed) && parsed,
            _ => false
        };
    }
}
