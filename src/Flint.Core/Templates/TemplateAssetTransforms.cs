// Flint 静态站点生成器
// 模板资产变换服务（FLUID-MIGRATION-PLAN P4-3/P4-4 服务化）：
// resources/css/js 的**产物型**变换（Concat/Copy/Fingerprint/FromString/
// Minify/Sass/Build）的引擎无关核心。Scriban 侧（TemplateResourceFunctions
// 的命名空间函数）与 Fluid 侧（FluidResourceFilters 的过滤器）共用本服务，
// 两侧各自只做参数形态解析（Scriban 的 params 数组 vs Liquid 的过滤器实参），
// 变换语义单一事实源在此。
//
// baseUrl 逐调用传入（不用静态）：多站点并行构建（集成测试 in-process）时
// 静态 baseUrl 会串站点——与 Scriban 侧实例级 _baseUrl 同口径。
//
// 产物登记：变换结果经调用方（渲染器）的 GeneratedResources 收集，由
// SiteBuilder 输出阶段写盘——否则模板引用的 RelPermalink 404。
//
// **无 Scriban 依赖**（2026-10-21 架构居中于 Fluid）：CompileSass 去掉
// ScriptObject 参数（Scriban 侧的 vars 形态在调用前转为 varsPrelude 文本），
// MinifyCss 直接内联实现，MinifyJs/BuildJs 经 AssetTransformCore 访问
// （签名干净的纯 string/IO 方法，不涉及 Scriban 类型）

using System.Buffers;
using Flint.Core.Assets;
using ImgCs;
using ImgCs.Imaging;

namespace Flint.Core.Templates;

/// <summary>
/// 资产变换服务：css/js 编译打包压缩与资源派生（指纹/拼接/构造）。
/// 全部静态无状态；外部 Sass CLI 调用与 EsmBundler 均为进程级纯函数
/// </summary>
public static class TemplateAssetTransforms
{
    /// <summary>CSS 压缩（直接内联实现，无 Scriban 依赖——2026-10-21 抽离）</summary>
    public static string MinifyCss(string css)
    {
        if (string.IsNullOrEmpty(css))
        {
            return "";
        }
        var s = System.Text.RegularExpressions.Regex.Replace(css, @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*([{};:,>])\s*", "$1");
        return s.Trim();
    }

    /// <summary>JS 压缩（委派 BuiltinTemplateFunctions——实现含 StripJsLineComments
    /// 等复杂辅助方法，搬移风险大于收益；签名干净不涉及 Scriban 类型）</summary>
    public static string MinifyJs(string js) => BuiltinTemplateFunctions.MinifyJs(js);

    /// <summary>
    /// css.Build 核心：资源内容可选压缩（@import 内联由 AssetPipeline 负责）
    /// </summary>
    public static TemplateResource BuildCss(TemplateResource resource, bool minify) =>
        resource.With(minify ? MinifyCss(resource.Content) : resource.Content);

    /// <summary>
    /// css.Sass/toCSS 核心：SCSS/Sass 经外部 Dart Sass CLI 编译（找不到 sass
    /// 或编译失败时回退内容直通，差异登记）；产物名按 targetPath 或缺省
    /// 同目录 .css。vars 仅 Scriban 侧可表达（ScriptObject 键值映射）；
    /// **Liquid 侧用 varsPrelude**——SCSS 变量定义前导文本（如
    /// <c>"$primary: #333;"</c>），编译前拼接到源前，覆盖同一用例且
    /// Liquid 原生可表达。Scriban 侧调用时先把 ScriptObject vars 转为
    /// varsPrelude 文本再传入（2026-10-21 抽离 ScriptObject 依赖）
    /// </summary>
    public static TemplateResource CompileSass(
        TemplateResource resource,
        string baseUrl,
        string? targetPath = null,
        string? varsPrelude = null)
    {
        var css = resource.Content;
        var ext = resource.SourcePath is { } sp ? Path.GetExtension(sp) : null;
        var compilable = resource.SourcePath is { } source && File.Exists(source) &&
                         (ext == ".scss" || ext == ".sass" || ext == ".css");
        if (compilable)
        {
            // vars 前导文本拼到源前（Hugo 的 hugo:vars 虚拟导入的 Flint 等价；
            // 只在编译路径生效——回退直通时不改变原内容）
            if (!string.IsNullOrEmpty(varsPrelude))
            {
                css = varsPrelude!.TrimEnd() + "\n" + css;
            }
            var loadPath = Path.GetDirectoryName(resource.SourcePath!);
            var indented = ext == ".sass";
            css = BuiltinTemplateFunctions.TryCompileWithSassCli(
                      css, loadPath, indented) ?? css;
        }

        var target = targetPath;
        if (string.IsNullOrEmpty(target))
        {
            var dir = Path.GetDirectoryName(resource.Name)?.Replace('\\', '/') ?? "";
            var file = Path.GetFileNameWithoutExtension(resource.Name);
            target = (dir.Length > 0 ? dir + "/" : "") + file + ".css";
        }

        // 编译产物是新资源（名字变 .css、内容变编译结果），RelPermalink 按
        // 站根约定重算（TemplateResource.Create 的 baseURL 子路径语义）
        return TemplateResource.Create(target, css, baseUrl);
    }

    /// <summary>
    /// js.Build 核心：ES module 打包（EsmBundler）+ TypeScript 入口扩展名改写
    /// （.ts → .js）+ 可选 MinifyJs；targetPath 决定产物名。Flint 无 esbuild，
    /// 打包为轻量 import 解析拼接（语义同 Scriban 侧 js.Build）
    /// </summary>
    public static TemplateResource BuildJs(
        string name,
        string content,
        string baseUrl,
        string? entryPath = null,
        string? targetPath = null,
        bool minify = false,
        bool esmOutput = false,
        string? paramsJson = null)
    {
        var outName = name;
        if (!string.IsNullOrEmpty(targetPath))
        {
            outName = targetPath;
        }
        else if (BuiltinTemplateFunctions.TypeScriptEntry(name) ||
                 BuiltinTemplateFunctions.TypeScriptEntry(entryPath))
        {
            // Hugo 语义：targetPath 缺省时按 MIME 改扩展名（.ts 产物是 .js）
            outName = Path.ChangeExtension(name, ".js");
        }

        var output = content;
        var needsBundle = output.Contains("import ", StringComparison.Ordinal) ||
                          output.Contains("export ", StringComparison.Ordinal);
        var needsStrip = BuiltinTemplateFunctions.TypeScriptEntry(entryPath);
        if (entryPath is not null && File.Exists(entryPath) && (needsBundle || needsStrip))
        {
            var bundled = BuiltinTemplateFunctions.EsmBundler.Bundle(entryPath, output, paramsJson, esmOutput);
            if (bundled is not null)
            {
                output = bundled;
            }
        }

        if (minify)
        {
            output = MinifyJs(output);
        }

        return TemplateResource.Create(outName, output, baseUrl);
    }

    /// <summary>resources.Fingerprint 核心：内容哈希进文件名（theme.css → theme.abcdef12.css）</summary>
    public static TemplateResource Fingerprint(TemplateResource resource, string algorithm = "sha256") =>
        resource.WithFingerprint(algorithm);

    /// <summary>
    /// resources.Concat 核心：多资源内容拼接为新资源（target 为产物名）。
    /// Hugo 的 Concat [TARGET] RESOURCES... 参数序由调用方解析
    /// </summary>
    public static TemplateResource Concat(string target, IReadOnlyList<TemplateResource> resources, string baseUrl)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var r in resources)
        {
            sb.Append(r.Content);
        }
        return TemplateResource.Create(target, sb.ToString(), baseUrl);
    }

    /// <summary>resources.Copy 核心：改名资源（内容不变）</summary>
    public static TemplateResource Copy(TemplateResource resource, string target, string baseUrl) =>
        TemplateResource.Create(target, resource.Content, baseUrl);

    /// <summary>resources.FromString 核心：虚拟资源构造（内容内联）</summary>
    public static TemplateResource FromString(string name, string content, string baseUrl) =>
        TemplateResource.Create(name, content, baseUrl);

    // ---- 图像几何变换（Liquid 侧真像素处理，2026-11-20）----
    //
    // 与 Scriban 侧的"登记直通"（TemplateResourceFunctions.ApplyImageOp）有意分流：
    // 兼容路径保证 Hugo 主题不断链（命名占位 + 原图字节），本路径（Liquid 新站点）
    // 真解码→变换→编码，产物尺寸真实。解码白名单与 ImageProcessor 一致
    //（3.1.12 的 6 个安全公告里 4 个在 TIFF 路径，白名单是攻击面缓解，两处必须同步）。

    /// <summary>变换结果构建内缓存：同一变换（op+spec+源内容指纹）全构建只处理
    /// 一次（同一头像被多页引用的常见形态）；跨构建持久化由 --cache 的
    /// "未变化产物免写盘"承担</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TemplateResource>
        ImageTransformCache = new();

    /// <summary>
    /// 图像几何变换（resize/fit/fill/crop）：真像素处理，产物内容指纹命名。
    /// 语义：<c>resize</c>/<c>fit</c> 等比缩放（单维按比例，两维 contain 框内）；
    /// <c>fill</c> cover（等比覆盖 + 居中裁剪到精确两维，缺维按原比例补齐）；
    /// <c>crop</c> 从原图中心裁出目标比例的最大矩形（不放大不缩小）。
    /// spec：<c>"300x200"</c> / <c>"300x"</c> / <c>"x200"</c>，尾部可带格式 token
    ///（<c>"300x200 webp"</c>，webp/png/jpg/gif）。SVG 等文本图像返回 null
    /// </summary>
    public static TemplateResource? TransformImage(
        TemplateResource resource,
        string opName,
        string? spec,
        string baseUrl,
        Func<string, ReadOnlyMemory<byte>?>? readBytes)
    {
        // 源字节：内联字节优先，位图资源装载期不读文本（Content 为空）时经
        // 提供者读盘；纯文本资源（svg）无像素可变换
        ReadOnlyMemory<byte> sourceBytes;
        if (resource.BinaryContent is { Length: > 0 } inline)
        {
            sourceBytes = inline;
        }
        else if (resource.Content.Length > 0)
        {
            return null;
        }
        else if (readBytes?.Invoke(resource.Name) is { Length: > 0 } fromDisk)
        {
            sourceBytes = fromDisk;
        }
        else
        {
            return null;
        }

        var parsed = ParseImageSpec(spec);
        if (parsed.Width is null && parsed.Height is null)
        {
            return null;
        }

        // 缓存 key：op + spec + 源内容指纹（前 16 字节 hex）
        Span<byte> hash = stackalloc byte[32];
        System.Security.Cryptography.SHA256.HashData(sourceBytes.Span, hash);
        var key = opName + "|" + spec + "|" + Convert.ToHexString(hash[..16]);
        return ImageTransformCache.GetOrAdd(key,
            _ => ProcessImage(resource, opName, parsed, baseUrl, sourceBytes));
    }

    /// <summary>探测图像尺寸（白名单内位图；文本图像/不可识别返回 null）——srcset 过滤器用它滤掉不小于原宽的档位</summary>
    public static (int Width, int Height)? ProbeImageSize(TemplateResource resource, Func<string, ReadOnlyMemory<byte>?>? readBytes)
    {
        var bytes = resource.BinaryContent is { Length: > 0 } b
            ? b
            : resource.Content.Length > 0 ? default : readBytes?.Invoke(resource.Name) ?? default;
        if (bytes.Length == 0)
        {
            return null;
        }

        // TryReadInfo 只解析头信息；非白名单/不可识别内容返回 false（与旧实现
        // UnknownImageFormatException 的降级空值一致）。动画 WebP 的 ANMF 容器
        // 不支持 TryReadInfo，用帧枚举取画布尺寸兜底。
        // EXIF 方向 5..8 的尺寸按显示坐标系报告：与 DecodeWhitelisted 的转正结果一致，
        // srcset 才不会按源宽生成"比原图还宽"的档位。
        if (ImageCodec.TryReadInfo(bytes.Span, out var info, out _))
        {
            var orientation = ImageMetadataSupport.ReadOrientation(bytes, ImageCodec.DetectFormat(bytes.Span));
            return orientation is 5 or 6 or 7 or 8
                ? (info.Height, info.Width)
                : (info.Width, info.Height);
        }

        var frames = new List<AnimationFrame>();
        if (ImageCodec.TryEnumerateFrames(bytes.Span, frames, out var canvas, out _) && frames.Count > 0)
        {
            return (canvas.Width, canvas.Height);
        }

        return null;
    }

    /// <summary>spec 解析："300x200 webp" → (300, 200, webp)；未给的维为 null</summary>
    internal static (int? Width, int? Height, string? Format) ParseImageSpec(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            return (null, null, null);
        }
        var parts = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var sizeToken = parts[0];
        string? format = parts.Length > 1 ? parts[^1].ToLowerInvariant() : null;
        var x = sizeToken.IndexOf('x');
        int? w = null;
        int? h = null;
        if (x < 0)
        {
            w = ParseDim(sizeToken);
        }
        else
        {
            if (x > 0)
            {
                w = ParseDim(sizeToken[..x]);
            }
            if (x < sizeToken.Length - 1)
            {
                h = ParseDim(sizeToken[(x + 1)..]);
            }
        }
        if (format is not ("webp" or "png" or "jpg" or "gif"))
        {
            format = null;
        }
        return (w, h, format);

        static int? ParseDim(string s) =>
            int.TryParse(s, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
    }

    private static TemplateResource ProcessImage(
        TemplateResource source,
        string opName,
        (int? Width, int? Height, string? Format) spec,
        string baseUrl,
        ReadOnlyMemory<byte> bytes)
    {
        var op = opName.ToLowerInvariant();
        var sourceFormat = ImageCodec.DetectFormat(bytes.Span);

        // 动画容器（GIF / APNG / 动画 WebP）：源多帧且输出格式与源一致时逐帧变换后
        // 按容器重建（imgcs 0.2.0 起三种都支持）；转其他格式时首帧即合理结果
        if (sourceFormat is ImgCs.ImageFormat.Gif or ImgCs.ImageFormat.Png or ImgCs.ImageFormat.Webp
            && ResolveAnimatedOutput(spec.Format, sourceFormat) == sourceFormat)
        {
            var animated = TryTransformAnimated(
                bytes, op, spec, sourceFormat, out var animWidth, out var animHeight);
            if (animated is not null)
            {
                var (animMedia, animExt) = sourceFormat switch
                {
                    ImgCs.ImageFormat.Gif => ("image/gif", ".gif"),
                    ImgCs.ImageFormat.Png => ("image/png", ".png"),
                    _ => ("image/webp", ".webp"),
                };
                return BuildResource(source, op, spec, baseUrl, animated, animMedia, animExt,
                    animWidth, animHeight);
            }
        }

        var pixels = DecodeWhitelisted(bytes, out var ow, out var oh);
        var plan = PlanGeometry(op, spec, ow, oh);
        var outPixels = ApplyPlan(pixels, ow, oh, plan);
        var (outBytes, mediaType, ext) = EncodeImage(
            outPixels, plan.OutputWidth, plan.OutputHeight, spec.Format, bytes.Span);
        // ICC 回写（srcset/resize 产物同样会丢 profile，见 ImageMetadataSupport 说明）
        var icc = ImageMetadataSupport.ReadRgbIccProfile(bytes, sourceFormat);
        outBytes = ImageMetadataSupport.InjectIccProfile(outBytes, mediaType, icc.Span);
        return BuildResource(source, op, spec, baseUrl, outBytes, mediaType, ext,
            plan.OutputWidth, plan.OutputHeight);
    }

    /// <summary>几何变换计划：先缩放（可省略）再裁剪（可省略），尺寸全部在计划期确定。
    /// 静态与动画路径共用同一套公式，保证两种产物在相同 spec 下尺寸一致</summary>
    private readonly record struct GeometryPlan(
        int OutputWidth,
        int OutputHeight,
        int ResizeWidth,
        int ResizeHeight,
        int CropX,
        int CropY,
        int CropWidth,
        int CropHeight);

    private static GeometryPlan PlanGeometry(
        string op,
        (int? Width, int? Height, string? Format) spec,
        int ow,
        int oh)
    {
        if (op is "resize" or "fit")
        {
            // 等比：单维按比例；两维 contain（取较小缩放比）
            double scale;
            if (spec.Width is { } w && spec.Height is { } h)
            {
                scale = Math.Min((double)w / ow, (double)h / oh);
            }
            else if (spec.Width is { } onlyW)
            {
                scale = (double)onlyW / ow;
            }
            else
            {
                scale = (double)spec.Height!.Value / oh;
            }
            var outW = Math.Max(1, (int)Math.Round(ow * scale));
            var outH = Math.Max(1, (int)Math.Round(oh * scale));
            return new GeometryPlan(outW, outH, outW, outH, 0, 0, 0, 0);
        }

        if (op is "fill")
        {
            // cover：缺维按原比例补齐，等比覆盖后居中裁到精确尺寸
            var targetW = spec.Width ?? (int)Math.Round(ow * (spec.Height!.Value / (double)oh));
            var targetH = spec.Height ?? (int)Math.Round(oh * (spec.Width!.Value / (double)ow));
            var cover = Math.Max((double)targetW / ow, (double)targetH / oh);
            var coverW = Math.Max(targetW, (int)Math.Ceiling(ow * cover));
            var coverH = Math.Max(targetH, (int)Math.Ceiling(oh * cover));
            return new GeometryPlan(targetW, targetH, coverW, coverH,
                (coverW - targetW) / 2, (coverH - targetH) / 2, targetW, targetH);
        }

        // crop：中心裁出目标比例的最大矩形（不放大不缩小）
        var ratioW = spec.Width ?? ow;
        var ratioH = spec.Height ?? oh;
        var cropScale = Math.Min(ow / (double)ratioW, oh / (double)ratioH);
        var rectW = Math.Min(ow, (int)Math.Round(ratioW * cropScale));
        var rectH = Math.Min(oh, (int)Math.Round(ratioH * cropScale));
        return new GeometryPlan(rectW, rectH, 0, 0,
            (ow - rectW) / 2, (oh - rectH) / 2, rectW, rectH);
    }

    /// <summary>按计划执行变换（ResizeWidth=0 表只裁不缩；CropWidth=0 表只缩不裁）</summary>
    private static byte[] ApplyPlan(byte[] pixels, int sourceWidth, int sourceHeight, in GeometryPlan plan)
    {
        if (plan.ResizeWidth == 0)
        {
            return CropTo(pixels, sourceWidth, sourceHeight,
                plan.CropX, plan.CropY, plan.CropWidth, plan.CropHeight);
        }

        var resized = plan.ResizeWidth == sourceWidth && plan.ResizeHeight == sourceHeight
            ? pixels
            : ResizeTo(pixels, sourceWidth, sourceHeight, plan.ResizeWidth, plan.ResizeHeight);

        return plan.CropWidth == 0
            ? resized
            : CropTo(resized, plan.ResizeWidth, plan.ResizeHeight,
                plan.CropX, plan.CropY, plan.CropWidth, plan.CropHeight);
    }

    /// <summary>动画容器逐帧变换并重建（GIF / APNG / 动画 WebP 按源格式编码）；
    /// 返回 null 表示非多帧（回落静态路径）。每帧整画布 + 逐帧重建，
    /// 体积大于帧差编码（与资产管线同口径，已登记）</summary>
    private static byte[]? TryTransformAnimated(
        ReadOnlyMemory<byte> bytes,
        string op,
        (int? Width, int? Height, string? Format) spec,
        ImgCs.ImageFormat format,
        out int outWidth,
        out int outHeight)
    {
        var frames = new List<AnimationFrame>();
        if (!ImageCodec.TryEnumerateFrames(bytes.Span, frames, out var canvas, out _) || frames.Count <= 1)
        {
            outWidth = 0;
            outHeight = 0;
            return null;
        }

        var plan = PlanGeometry(op, spec, canvas.Width, canvas.Height);
        var transformedFrames = new AnimationFrame[frames.Count];
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            var transformed = ApplyPlan(frame.Pixels.ToArray(), canvas.Width, canvas.Height, plan);
            transformedFrames[i] = new AnimationFrame(
                transformed, frame.DelayMilliseconds, 0, 0, plan.OutputWidth, plan.OutputHeight);
        }

        var loopCount = ImageCodec.TryReadAnimationInfo(bytes.Span, out var animationInfo, out _)
            ? animationInfo.LoopCount
            : 0;

        byte[] output;
        int written;
        EncodeError error;
        switch (format)
        {
            case ImgCs.ImageFormat.Gif:
                output = new byte[ImageCodec.GetMaxEncodedSizeGifFrames(plan.OutputWidth, plan.OutputHeight, frames.Count)];
                if (!ImageCodec.TryEncodeGifFrames(
                        transformedFrames, plan.OutputWidth, plan.OutputHeight,
                        new GifAnimationEncodeOptions { LoopCount = loopCount },
                        output, out written, out error))
                {
                    throw new InvalidOperationException($"动画 GIF 编码失败: {error}");
                }

                break;

            case ImgCs.ImageFormat.Png:
                output = new byte[ImageCodec.GetMaxEncodedSizePngFrames(plan.OutputWidth, plan.OutputHeight, frames.Count)];
                if (!ImageCodec.TryEncodePngFrames(
                        transformedFrames, plan.OutputWidth, plan.OutputHeight,
                        new ApngEncodeOptions { LoopCount = loopCount },
                        output, out written, out error))
                {
                    throw new InvalidOperationException($"动画 APNG 编码失败: {error}");
                }

                break;

            case ImgCs.ImageFormat.Webp:
                output = new byte[ImageCodec.GetMaxEncodedSizeWebpFrames(plan.OutputWidth, plan.OutputHeight, frames.Count)];
                if (!ImageCodec.TryEncodeWebpFrames(
                        transformedFrames, plan.OutputWidth, plan.OutputHeight,
                        new WebpAnimationEncodeOptions { LoopCount = loopCount, Quality = 85 },
                        output, out written, out error))
                {
                    throw new InvalidOperationException($"动画 WebP 编码失败: {error}");
                }

                break;

            default:
                outWidth = 0;
                outHeight = 0;
                return null;
        }

        outWidth = plan.OutputWidth;
        outHeight = plan.OutputHeight;
        return output.AsSpan(0, written).ToArray();
    }

    /// <summary>spec 的格式 token 对应的目标格式；缺省为源格式（动画路径只在同格式时启用）</summary>
    private static ImgCs.ImageFormat ResolveAnimatedOutput(string? formatToken, ImgCs.ImageFormat sourceFormat) =>
        formatToken switch
        {
            "gif" => ImgCs.ImageFormat.Gif,
            "png" => ImgCs.ImageFormat.Png,
            "webp" => ImgCs.ImageFormat.Webp,
            _ => sourceFormat,
        };

    /// <summary>产物登记：指纹命名（同参数同内容 = 同名，--cache 二次构建免写盘）</summary>
    private static TemplateResource BuildResource(
        TemplateResource source,
        string op,
        (int? Width, int? Height, string? Format) spec,
        string baseUrl,
        byte[] outBytes,
        string mediaType,
        string ext,
        int outW,
        int outH)
    {
        var nameHash = System.Security.Cryptography.SHA256.HashData(outBytes);
        var file = System.IO.Path.GetFileNameWithoutExtension(source.Name);
        var dir = System.IO.Path.GetDirectoryName(source.Name)?.Replace((char)92, '/') ?? "";
        var safeSpec = (spec.Width?.ToString() ?? "") + "x" + (spec.Height?.ToString() ?? "");
        var newName = (dir.Length > 0 ? dir + "/" : "")
            + file + "_" + op + "_" + safeSpec.Replace(' ', '_')
            + "_" + Convert.ToHexString(nameHash)[..8].ToLowerInvariant() + ext;
        var created = TemplateResource.Create(newName, "", baseUrl);
        return new TemplateResource
        {
            Name = created.Name,
            Title = created.Title,
            ResourceType = "image",
            MediaType = mediaType,
            Content = "",
            BinaryContent = outBytes,
            RelPermalink = created.RelPermalink,
            Permalink = created.Permalink,
            Width = outW,
            Height = outH
        };
    }

    /// <summary>白名单解码为 RGBA8（与 ImageProcessor 同清单：png/jpeg/gif/webp/bmp）
    /// 模板图像变换产物会进 ImageTransformCache，这里直接分配精确大小缓冲，
    /// 不做池化——所有权简单，且缓存命中后不再重复解码</summary>
    private static byte[] DecodeWhitelisted(ReadOnlyMemory<byte> bytes, out int width, out int height)
    {
        var span = bytes.Span;
        var format = ImageCodec.DetectFormat(span);
        if (format is not (ImgCs.ImageFormat.Png or ImgCs.ImageFormat.Jpeg or ImgCs.ImageFormat.Gif
            or ImgCs.ImageFormat.Webp or ImgCs.ImageFormat.Bmp))
        {
            throw new InvalidOperationException(
                $"不支持的图像格式（仅允许 png/jpeg/gif/webp/bmp）：{format}");
        }

        // EXIF 方向：解码时转正（编码不回写 EXIF，与 ImageProcessor 同口径）
        var decodeOptions = new DecodeOptions { ApplyOrientation = true };
        if (!ImageCodec.TryReadInfo(span, out var info, out var infoError, decodeOptions))
        {
            // 动画 WebP（ANMF 容器）不支持 TryReadInfo：取首帧作为静态源
            var animatedFrames = new List<AnimationFrame>();
            if (ImageCodec.TryEnumerateFrames(span, animatedFrames, out var animatedCanvas, out _)
                && animatedFrames.Count > 0)
            {
                width = animatedCanvas.Width;
                height = animatedCanvas.Height;
                var firstPixels = animatedFrames[0].Pixels.ToArray();
                var expected = checked((long)width * height * 4);
                if (firstPixels.LongLength != expected)
                {
                    throw new InvalidOperationException($"动画首帧尺寸不匹配: {firstPixels.LongLength} != {expected}");
                }

                return firstPixels;
            }

            throw new InvalidOperationException($"无法读取图像头信息: {infoError}");
        }

        width = info.Width;
        height = info.Height;
        var length = checked((long)width * height * 4);
        if (length > int.MaxValue)
        {
            throw new InvalidOperationException($"图像尺寸过大: {width}x{height}");
        }

        var pixels = new byte[(int)length];
        if (!ImageCodec.TryDecodeInto(span, pixels, width * 4, out _, out var decodeError, decodeOptions))
        {
            throw new InvalidOperationException($"图像解码失败: {decodeError}");
        }

        // PNG/WebP 的 EXIF 方向不在 imgcs 的 ApplyOrientation 能力位内，补像素级转正；
        // 转正后宽高可能互换，调用方的几何计划必须按显示尺寸计算
        var orientation = ImageMetadataSupport.ReadOrientation(bytes, format);
        return orientation is >= 2 and <= 8
            ? ImageMetadataSupport.ApplyOrientation(pixels, width, height, orientation, out width, out height)
            : pixels;
    }

    /// <summary>Lanczos3 等比缩放到精确尺寸</summary>
    private static byte[] ResizeTo(byte[] pixels, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        var length = checked((long)targetWidth * targetHeight * 4);
        if (length > int.MaxValue)
        {
            throw new InvalidOperationException($"目标图像尺寸过大: {targetWidth}x{targetHeight}");
        }

        var output = new byte[(int)length];
        if (!ImageOps.Resize(
                new ImageView(pixels, sourceWidth, sourceHeight, sourceWidth * 4),
                output,
                targetWidth,
                targetHeight,
                targetWidth * 4,
                ResizeOptions.Default,
                out var error))
        {
            throw new InvalidOperationException($"图像缩放失败: {error}");
        }

        return output;
    }

    /// <summary>按矩形裁剪（不缩放）</summary>
    private static byte[] CropTo(byte[] pixels, int sourceWidth, int sourceHeight, int x, int y, int width, int height)
    {
        var length = checked((long)width * height * 4);
        if (length > int.MaxValue)
        {
            throw new InvalidOperationException($"目标图像尺寸过大: {width}x{height}");
        }

        var output = new byte[(int)length];
        if (!ImageOps.Crop(
                new ImageView(pixels, sourceWidth, sourceHeight, sourceWidth * 4),
                x,
                y,
                width,
                height,
                output,
                width * 4,
                out var error))
        {
            throw new InvalidOperationException($"图像裁剪失败: {error}");
        }

        return output;
    }

    /// <summary>编码：格式 token 优先，缺省按源格式；质量 85 与构建期管线一致</summary>
    private static (byte[] Bytes, string MediaType, string Ext) EncodeImage(
        byte[] rgba, int width, int height, string? format, ReadOnlySpan<byte> source)
    {
        var sourceFormat = ImageCodec.DetectFormat(source);
        var effective = format ?? (sourceFormat switch
        {
            ImgCs.ImageFormat.Png => "png",
            ImgCs.ImageFormat.Gif => "gif",
            ImgCs.ImageFormat.Webp => "webp",
            _ => "jpg",
        });
        var stride = width * 4;
        // 与 ImageProcessor 同口径：固定 4:4:4（imgcs 4:2:0 的色度重采样质量不足）
        return effective switch
        {
            "png" => EncodePng(rgba, width, height, stride),
            "webp" => EncodeWebpLossy(rgba, width, height, stride, 85),
            "gif" => EncodeGif(rgba, width, height, stride),
            _ => EncodeJpeg(rgba, width, height, stride, 85)
        };
    }

    private static (byte[] Bytes, string MediaType, string Ext) EncodeJpeg(
        byte[] rgba, int width, int height, int stride, int quality)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Jpeg);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodeJpeg(rgba, width, height, stride,
                new JpegEncodeOptions { Quality = Math.Clamp(quality, 1, 100), Sampling = JpegSampling.Ycbcr444 },
                buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"JPEG 编码失败: {error}");
        }

        return (buffer[..written], "image/jpeg", ".jpg");
    }

    private static (byte[] Bytes, string MediaType, string Ext) EncodePng(
        byte[] rgba, int width, int height, int stride)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Png);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodePng(rgba, width, height, stride,
                new PngEncodeOptions { CompressionLevel = PngCompressionLevel.Best },
                buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"PNG 编码失败: {error}");
        }

        return (buffer[..written], "image/png", ".png");
    }

    private static (byte[] Bytes, string MediaType, string Ext) EncodeWebpLossy(
        byte[] rgba, int width, int height, int stride, int quality)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Webp);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodeWebpLossy(rgba, width, height, stride,
                new WebpLossyEncodeOptions { Quality = Math.Clamp(quality, 1, 100) },
                buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"WebP 编码失败: {error}");
        }

        return (buffer[..written], "image/webp", ".webp");
    }

    private static (byte[] Bytes, string MediaType, string Ext) EncodeGif(
        byte[] rgba, int width, int height, int stride)
    {
        var capacity = ImageCodec.GetMaxEncodedSize(width, height, ImgCs.ImageFormat.Gif);
        var buffer = new byte[capacity];
        if (!ImageCodec.TryEncodeGif(rgba, width, height, stride,
                GifEncodeOptions.Default, buffer, out var written, out var error))
        {
            throw new InvalidOperationException($"GIF 编码失败: {error}");
        }

        return (buffer[..written], "image/gif", ".gif");
    }
}
