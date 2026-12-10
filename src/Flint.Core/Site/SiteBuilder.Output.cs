// Flint 静态站点生成器
// SiteBuilder 输出写入聚合：输出目录清理、资源处理、sitemap/feed、文件写入与输出路径计算

using System.Collections.Concurrent;
using Flint.Core.Abstractions;
using Flint.Core.Assets;
using Flint.Core.Configuration;
using Flint.Core.Content;
using Flint.Core.IO;
using Flint.Core.Models;
using Flint.Core.Templates;

namespace Flint.Core.Site;

/// <summary>
/// 站点构建器（partial）：输出写入聚合
/// </summary>
public sealed partial class SiteBuilder
{
    /// <inheritdoc />
    public async ValueTask CleanAsync(
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        // 通用护栏：递归删除不可逆，拒绝盘根/一级目录/当前工作目录及其祖先——
        // 这些路径不可能是合法输出目录，只可能是误配
        var full = Path.GetFullPath(outputPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var root = Path.GetPathRoot(full)?
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) ?? string.Empty;
        // 两端 trim：root 截断后残留的前导分隔符会让 Split 产出空首段，深度虚增
        var relative = full[root.Length..]
            .Trim(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var depth = string.IsNullOrEmpty(relative)
            ? 0
            : relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length;
        var cwd = Environment.CurrentDirectory
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var isCwdOrAncestor = string.Equals(full, cwd, StringComparison.OrdinalIgnoreCase)
            || cwd.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        if (depth <= 1 || isCwdOrAncestor)
        {
            throw new InvalidOperationException(
                $"拒绝清理危险路径: {full}（盘根、一级目录、当前工作目录及其祖先不可作为输出目录删除）");
        }

        if (Directory.Exists(full))
        {
            await Task.Run(() =>
            {
                Directory.Delete(full, recursive: true);
            }, cancellationToken);
        }
    }

    /// <summary>
    /// 资产索引（B2.1/B2.2）：记录「源相对路径 → 源 mtime/size/哈希 + 产物相对路径/
    /// 哈希/mtime/size」。命中时跳过读文件、处理与写盘；任一字段不符即重处理
    /// </summary>
    private AssetIndexStore? _assetIndex;
    private string? _assetIndexBlobPath;
    private string _assetSourceRoot = "";

    /// <summary>
    /// 初始化资产索引（CachePath 为空时整体禁用——与内容/输出缓存同口径）
    /// </summary>
    private void InitAssetIndex(BuildOptions options)
    {
        _assetIndex = null;
        _assetIndexBlobPath = null;
        if (string.IsNullOrEmpty(options.CachePath))
        {
            return;
        }

        Directory.CreateDirectory(options.CachePath);
        EnsureCacheGitignore(options.CachePath);
        _assetSourceRoot = Path.GetFullPath(options.SourcePath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        // 站点标识 = 源目录规范路径哈希：跨站点共用缓存目录时整表失效
        var siteHash = ContentHashCache.ComputeHash64(
            System.Text.Encoding.UTF8.GetBytes(_assetSourceRoot));
        _assetIndexBlobPath = Path.Combine(options.CachePath, "assets.blob");
        _assetIndex = AssetIndexStore.Load(_assetIndexBlobPath, siteHash);
    }

    /// <summary>
    /// 资产索引命中判定：源 mtime+size 与产物存在且 mtime+size 四者一致。
    /// 任一项不符返回 false（调用方重读重处理）
    /// </summary>
    private bool TryReuseAssetFromIndex(
        string sourcePath, FileInfo sourceInfo, string outputRoot, out AssetIndexEntry hit)
    {
        hit = null!;
        if (_assetIndex is null)
        {
            return false;
        }

        var sourceRel = ContentCacheRelPath(Path.GetFullPath(sourcePath), _assetSourceRoot);
        if (!_assetIndex.TryGet(sourceRel, out var entry) ||
            entry.SourceMtimeTicks != sourceInfo.LastWriteTimeUtc.Ticks ||
            entry.SourceSize != sourceInfo.Length)
        {
            return false;
        }

        var outAbs = Path.Combine(outputRoot, entry.OutputRelative.Replace('/', Path.DirectorySeparatorChar));
        var outInfo = new FileInfo(outAbs);
        if (!outInfo.Exists ||
            outInfo.LastWriteTimeUtc.Ticks != entry.OutputMtimeTicks ||
            outInfo.Length != entry.OutputSize)
        {
            return false;
        }

        hit = entry;
        return true;
    }

    /// <summary>记录资产源条目的前半（产物 mtime/size 未知，写盘后由 UpdateAssetOutputInIndex 补齐）</summary>
    private void RecordAssetSourceInIndex(string sourcePath, FileInfo sourceInfo, ProcessedAsset processed, string outputRelative)
    {
        if (_assetIndex is null)
        {
            return;
        }

        var sourceRel = ContentCacheRelPath(Path.GetFullPath(sourcePath), _assetSourceRoot);
        _assetIndex.Set(sourceRel, new AssetIndexEntry(
            sourceInfo.LastWriteTimeUtc.Ticks,
            sourceInfo.Length,
            processed.ContentHash,
            outputRelative,
            processed.ContentHash,
            OutputMtimeTicks: 0,
            OutputSize: -1));
    }

    /// <summary>写盘后补齐产物 mtime/size（D43/B2.7：下一轮跳过写盘据此判定）</summary>
    private void UpdateAssetOutputInIndex(string sourcePath, string assetOutputAbs)
    {
        if (_assetIndex is null)
        {
            return;
        }

        var sourceRel = ContentCacheRelPath(Path.GetFullPath(sourcePath), _assetSourceRoot);
        if (!_assetIndex.TryGet(sourceRel, out var entry))
        {
            return;
        }

        var outInfo = new FileInfo(assetOutputAbs);
        if (!outInfo.Exists)
        {
            return;
        }

        _assetIndex.Set(sourceRel, entry with
        {
            OutputMtimeTicks = outInfo.LastWriteTimeUtc.Ticks,
            OutputSize = (int)outInfo.Length
        });
    }

    /// <summary>收尾回写资产索引（失败记 CACHE001 告警不阻断构建）</summary>
    private void SaveAssetIndex(ConcurrentBag<BuildWarning> warnings)
    {
        if (_assetIndex is null || string.IsNullOrEmpty(_assetIndexBlobPath))
        {
            return;
        }

        try
        {
            _assetIndex.Save(_assetIndexBlobPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add(new BuildWarning
            {
                WarningCode = "CACHE001",
                Message = $"资产索引写入失败（不影响本次构建产物，下次构建将全量处理资产）: {ex.Message}",
                FilePath = _assetIndexBlobPath
            });
        }
    }

    private async Task<List<ProcessedAsset>> ProcessAssetsAsync(
        string sourcePath,
        IReadOnlyList<string> themeNames,
        BuildOptions options,
        SiteConfig config,
        ConcurrentBag<BuildError> errors,
        CancellationToken cancellationToken,
        string basePathPrefix = "")
    {
        // 资源收集（对齐 Hugo 语义）：站点 assets/static 优先，主题目录回退——
        // 同一输出相对路径站点覆盖主题。**输出前缀语义**（Hugo 对齐，2026-09-10 实证）：
        //   static/ 内容映射到输出根（static/css/a.css → public/css/a.css）
        //   assets/ 内容保留 assets/ 前缀（Flint 扩展：assets 直接发布，Hugo 需 resources.Get）
        // 键 = 输出相对路径，站点先注册即形成覆盖（与模板查找同规则）。
        // **basePathPrefix**：baseURL 子路径（如 fixit/）——多主题站按子路径
        // 归并单一端口时，静态资源也要落到各主题子目录
        var outputPrefixBase = string.IsNullOrEmpty(basePathPrefix)
            ? ""
            : basePathPrefix.Trim('/') + "/";
        //   assets/ 内容保留 assets/ 前缀（Flint 扩展：assets 直接发布，Hugo 需 resources.Get）
        // 键 = 输出相对路径，站点先注册即形成覆盖（与模板查找同规则）
        var assetsByRelative = new Dictionary<string, (string Path, bool IsTheme, string OutputRelative, bool IsStatic)>(StringComparer.OrdinalIgnoreCase);
        // **资源发布在站根**（对齐 Hugo v0.166 实测：`assets/main.css` 的
        // `.RelPermalink` = `/main.css`，即"相对 assets/ 根"，不加 `assets/` 前缀）。
        // 此前统一放到 `/assets/…`：链接文本与 Hugo 全线不同，且**主题 CSS 内的相对引用
        // 会 404**（hugo-paper 的 `url(./theme.png)`：Hugo 下解析为 /theme.png ✔、
        // Flint 下解析为 /assets/theme.png ✗）。static/ 本就映射到输出根，两者同前缀即
        // Hugo 的"站点资源同一命名空间"语义（static 先收集 → 同路径时 static 胜）
        // assetDir/staticDir 由配置驱动（config.assetDir/staticDir），空值取 Hugo 默认名。
        // 此前写死字面量，配置里改了也无效（校验却照常通过）
        var assetDirName = string.IsNullOrEmpty(config.AssetDir) ? "assets" : config.AssetDir;
        var staticDirName = string.IsNullOrEmpty(config.StaticDir) ? "static" : config.StaticDir;
        // 覆盖顺序（D09 修复，2026-12-09）：static 先收集、assets 后收集。
        // TryAdd 先到先得 → 同路径 static 胜，与 Hugo 语义及注释一致。
        // 此前 assets 先收集，同路径实际 assets 胜（与注释相反）
        CollectAssetFiles(Path.Combine(sourcePath, staticDirName), outputPrefixBase, isTheme: false, isStatic: true, assetsByRelative);
        CollectAssetFiles(Path.Combine(sourcePath, assetDirName), outputPrefixBase, isTheme: false, isStatic: false, assetsByRelative);

        // 主题列表按序收集（前面的优先，TryAdd 先到先得形成覆盖链）
        foreach (var themeName in themeNames)
        {
            var themeRoot = Path.Combine(sourcePath, "themes", themeName);
            CollectAssetFiles(Path.Combine(themeRoot, "static"), outputPrefixBase, isTheme: true, isStatic: true, assetsByRelative);
            CollectAssetFiles(Path.Combine(themeRoot, "assets"), outputPrefixBase, isTheme: true, isStatic: false, assetsByRelative);
        }

        var results = new ConcurrentBag<ProcessedAsset>();

        await Parallel.ForEachAsync(
            assetsByRelative,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = options.Parallelism,
                CancellationToken = cancellationToken
            },
            async (entry, ct) =>
            {
                var (outputRelative, (filePath, _, _, isStatic)) = entry;
                try
                {
                    // FileInfo 构造即完成一次 stat（与内容扫描 T4.6 同法）：
                    // LastWriteTimeUtc 从 FileInfo 取，与 ReadAllBytesAsync 合并后
                    // 每资产省一次独立 GetLastWriteTimeUtc 系统调用
                    var info = new FileInfo(filePath);

                    // 资产索引命中（B2.2/B2.7）：源 mtime+size 与产物 mtime+size 全一致
                    // → 不读文件、不处理、不写盘
                    if (TryReuseAssetFromIndex(filePath, info, options.OutputPath, out var indexHit))
                    {
                        results.Add(new ProcessedAsset
                        {
                            OutputPath = Path.Combine(
                                options.OutputPath,
                                indexHit.OutputRelative.Replace('/', Path.DirectorySeparatorChar)),
                            MediaType = GetMediaType(filePath),
                            Content = ReadOnlyMemory<byte>.Empty,
                            ContentHash = indexHit.SourceHash,
                            FingerprintedPath = null,
                            SourcePath = filePath,
                            AlreadyOnDisk = true,
                            OriginalSize = (int)info.Length
                        });
                        return;
                    }

                    // static 直通（B1.6，对齐 Hugo 语义）：static/ 原样拷贝，不进
                    // 图片/Sass/JS 处理管线，不生成指纹名。默认取消 static 图片重编码；
                    // build.optimizeStaticImages=true 时恢复旧行为（走下方处理分支）
                    if (isStatic && !options.OptimizeStaticImages)
                    {
                        var bytes = await File.ReadAllBytesAsync(filePath, ct);
                        var outputPath = Path.Combine(
                            options.OutputPath, outputRelative.Replace('/', Path.DirectorySeparatorChar));
                        var staticAsset = new ProcessedAsset
                        {
                            OutputPath = outputPath,
                            MediaType = GetMediaType(filePath),
                            Content = bytes,
                            ContentHash = ContentHasher.ComputeHash(bytes),
                            FingerprintedPath = null, // static 原样拷贝：无指纹别名
                            SourcePath = filePath,
                            OriginalSize = bytes.Length
                        };
                        RecordAssetSourceInIndex(filePath, info, staticAsset, outputRelative);
                        results.Add(staticAsset);
                        return;
                    }

                    var asset = new AssetFile
                    {
                        SourcePath = filePath,
                        MediaType = GetMediaType(filePath),
                        Content = await File.ReadAllBytesAsync(filePath, ct),
                        ModifiedTime = info.LastWriteTimeUtc
                    };

                    var processed = await _assetPipeline.ProcessAsync(asset, ct);
                    // 输出路径以收集期计算的「输出相对路径」为准（含 static 剥前缀、
                    // 主题链剥离）——不依赖物理路径推导，站点与主题资源统一命名空间
                    processed = RepathAsset(processed, outputRelative, options.OutputPath);
                    RecordAssetSourceInIndex(filePath, info, processed, outputRelative);
                    results.Add(processed);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    errors.Add(new BuildError
                    {
                        FilePath = filePath,
                        Line = 0,
                        Column = 0,
                        Message = ex.Message,
                        ErrorCode = "ASSET001"
                    });
                }
            });

        return [.. results];
    }

    /// <summary>
    /// 按输出相对路径重定位资源产物（OutputPath 与 FingerprintedPath 同步）；
    /// 指纹文件名沿用处理器的 ContentHash，仅目录前缀被替换
    /// </summary>
    private static ProcessedAsset RepathAsset(ProcessedAsset asset, string outputRelative, string outputRoot)
    {
        var outputPath = Path.Combine(
            outputRoot, outputRelative.Replace('/', Path.DirectorySeparatorChar));
        string? fingerprinted = null;
        if (!string.IsNullOrEmpty(asset.FingerprintedPath) && !string.IsNullOrEmpty(asset.ContentHash))
        {
            fingerprinted = Path.Combine(
                Path.GetDirectoryName(outputPath) ?? string.Empty,
                $"{Path.GetFileNameWithoutExtension(outputPath)}.{asset.ContentHash[..8]}{Path.GetExtension(outputPath)}");
        }
        return asset with { OutputPath = outputPath, FingerprintedPath = fingerprinted };
    }

    /// <summary>
    /// 收集目录下的资源到「输出相对路径 → (物理路径, 是否主题)」字典。
    /// outputPrefix 为输出前缀（assets/ 保留、static/ 为空表示映射到输出根）；
    /// TryAdd 先到先得形成站点覆盖主题的优先级链
    /// </summary>
    private static void CollectAssetFiles(
        string directory, string outputPrefix, bool isTheme, bool isStatic,
        Dictionary<string, (string Path, bool IsTheme, string OutputRelative, bool IsStatic)> assetsByRelative)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(directory, file).Replace('\\', '/');
            var key = outputPrefix + rel;
            assetsByRelative.TryAdd(key, (file, isTheme, key, isStatic));
        }
    }

    /// <summary>
    /// 收集目录下的资源文件到 relativeKey → 物理路径 字典；键 = "<segment>/<相对路径>"。
    /// 已存在的键不覆盖（先注册者胜——站点先于主题注册即形成覆盖语义）
    /// </summary>
    private static void CollectAssetFiles(
        string directory, string segment, bool isTheme,
        Dictionary<string, (string Path, bool IsTheme)> assetsByRelative)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(directory, file).Replace('\\', '/');
            var key = segment + "/" + rel;
            assetsByRelative.TryAdd(key, (file, isTheme));
        }
    }

    private async Task GenerateSitemapAndFeedsAsync(
        List<PageContext> pages,
        SiteContext siteContext,
        SiteConfig config,
        BuildOptions options,
        CancellationToken cancellationToken)
    {
        // disableKinds 消费点（对齐 Hugo 语义）：RSS/sitemap 可被配置禁用；
        // outputs 配置消费点（T3.2）：home 输出格式列表不含 rss 时不产出订阅文件
        var disabled = config.DisableKinds;
        var sitemapDisabled = disabled.Contains("sitemap", StringComparer.OrdinalIgnoreCase)
            || disabled.Contains("Sitemap", StringComparer.OrdinalIgnoreCase);
        var rssDisabled = disabled.Contains("rss", StringComparer.OrdinalIgnoreCase)
            || disabled.Contains("RSS", StringComparer.OrdinalIgnoreCase)
            || !OutputFormats.Includes(config.Outputs.Home, "rss");

        var homePage = pages.FirstOrDefault(p => p.Kind == "home") ?? pages.FirstOrDefault();

        // **baseURL 子路径前缀**：sitemap/RSS/atom 也要落到各主题子目录
        var feedPrefix = Flint.Core.Templates.TemplateResource.BasePathOf(config.BaseURL)
            .TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var feedRoot = string.IsNullOrEmpty(feedPrefix)
            ? options.OutputPath
            : Path.Combine(options.OutputPath, feedPrefix);
        Directory.CreateDirectory(feedRoot);

        // 生成 Sitemap（主题兼容批次二 #9：站点/主题 sitemap 模板存在时覆盖内置生成器）
        if (!sitemapDisabled)
        {
            if (_templateRenderer.TemplateExists("sitemap"))
            {
                var ctx = new TemplateContext { Site = siteContext, Page = homePage ?? new PageContext
                {
                    Title = config.Title, Content = "", Permalink = config.BaseURL,
                    RelPermalink = "/", Date = DateTimeOffset.MinValue, Tags = [], Categories = [],
                    WordCount = 0, ReadingTime = TimeSpan.Zero, Type = "home"
                }};
                var sitemap = await _templateRenderer.RenderAsync("sitemap", ctx, cancellationToken);
                await File.WriteAllTextAsync(Path.Combine(feedRoot, "sitemap.xml"), sitemap, cancellationToken);
            }
            else
            {
                var sitemapGenerator = new SitemapGenerator(config.BaseURL);
                var sitemap = sitemapGenerator.Generate(pages);
                await File.WriteAllTextAsync(Path.Combine(feedRoot, "sitemap.xml"), sitemap, cancellationToken);
            }
        }

        if (rssDisabled)
        {
            return;
        }

        // 生成 RSS Feed
        var feedOptions = new FeedOptions
        {
            Title = config.Title,
            BaseUrl = config.BaseURL,
            Language = config.LanguageCode,
            FeedPath = "/rss.xml"
        };
        var feedGenerator = new FeedGenerator(feedOptions);

        // 主题兼容批次二 #9：rss 模板存在时覆盖内置生成器
        var useTemplate = _templateRenderer.TemplateExists("rss");
        if (useTemplate)
        {
            var rssCtx = new TemplateContext { Site = siteContext, Page = homePage ?? new PageContext
            {
                Title = config.Title, Content = "", Permalink = config.BaseURL,
                RelPermalink = "/", Date = DateTimeOffset.MinValue, Tags = [], Categories = [],
                WordCount = 0, ReadingTime = TimeSpan.Zero, Type = "home"
            }};
            var rssContent = await _templateRenderer.RenderAsync("rss", rssCtx, cancellationToken);
            await WriteRssAliasesAsync(options, rssContent, cancellationToken, feedRoot);
        }
        else
        {
            var rss = feedGenerator.GenerateRss(pages);
            await WriteRssAliasesAsync(options, rss, cancellationToken, feedRoot);

            // 生成 Atom Feed
            feedOptions = feedOptions with { FeedPath = "/atom.xml" };
            var atomGenerator = new FeedGenerator(feedOptions);
            var atom = atomGenerator.GenerateAtom(pages);
            var atomPath = Path.Combine(feedRoot, "atom.xml");
            await File.WriteAllTextAsync(atomPath, atom, cancellationToken);
        }

        // **各列表页的 RSS**（Hugo v0.166 探针）：home/section/taxonomy/term 各自产出
        // `<列表页>/index.xml`（如 /posts/index.xml、/tags/intro/index.xml）。主题 head 里的
        // `.OutputFormats.Get "rss"` 链接指向这些文件——列表页缺 RSS 产物时
        // `<link rel="alternate">` 404（ananke 全站 9 个 index.xml 缺失，实测）。
        // **home 也在这个循环里**：上方别名先写一份全站 feed 到 index.xml/rss.xml，
        // 随后 home 的列表页 feed 覆盖 index.xml（Hugo 语义：/index.xml 是 home 的
        // `.Pages` 订阅，不是全站订阅；rss.xml 是 Flint 历史别名，保留全站形态）。
        // 此前注释写"此处只处理其余列表页"与代码不符。
        // **注意顺序**：rss 模板存在时必须**先写完根 RSS 再循环各列表页**——
        // 原先模板分支 `return` 会跳过列表页 RSS（blog-awesome/fixit 实测）
        // **每个列表页（含分页页）各自产出 RSS**：Hugo v0.166 探针——/posts/ 产出
        // /posts/index.xml，分页页产出 /posts/page/2/index.xml；taxonomy/term 同理。
        // 主题 head 的 `.OutputFormats.Get "rss"` 链接指向这些文件——缺产物即 404
        //（ananke 全站 9 个 index.xml 缺失、fixit/loveit 订阅链接缺失，实测）。
        // 分页信息来自分页注册表（模板调用过 .Paginate/.Paginator 的列表页才登记）
        // **taxonomy/term 页不在 pageContexts 里**（分类渲染阶段单独构建），需并入
        // #11 并行生成：大 taxonomy 站点（千级词条）串行逐页渲染/写盘是构建
        // 尾部长尾；渲染并发安全与第 8/9 阶段同机制（FeedGenerator 无状态、
        // RenderAsync 已被并行渲染路径证明）。
        // **按 target 去重**：同一 index.xml 可能多来源重复入列（TaxonomyFeedContexts
        // 跨构建累积 + 列表页双集合），串行时后写覆盖先写无碍，并行下同文件
        // 双写是 IO 竞态（实测 tags/index.xml "being used by another process"）。
        // 反向遍历保留正序**最后**一条，与串行最终产物一致
        var listFeedPages = pages
            .Where(p => p.Kind is "home" or "section" or "taxonomy" or "term" &&
                        !string.IsNullOrEmpty(p.RelPermalink))
            .Concat(TaxonomyFeedContexts.Where(c => c.Pages is { Count: > 0 }))
            .ToList();

        string FeedTargetOf(PageContext listPage)
        {
            var baseRel = listPage.RelPermalink!.TrimEnd('/');
            if (baseRel.Length == 0)
            {
                baseRel = "/";
            }
            return Path.Combine(
                options.OutputPath, baseRel.TrimStart('/').Replace('/', Path.DirectorySeparatorChar), "index.xml");
        }

        var uniqueFeedWrites = new Dictionary<string, PageContext>(StringComparer.OrdinalIgnoreCase);
        for (var i = listFeedPages.Count - 1; i >= 0; i--)
        {
            uniqueFeedWrites.TryAdd(FeedTargetOf(listFeedPages[i]), listFeedPages[i]);
        }

        await Parallel.ForEachAsync(
            uniqueFeedWrites,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Environment.ProcessorCount,
                CancellationToken = cancellationToken
            },
            async (write, ct) =>
            {
                var (target, listPage) = write;
                var baseRel = listPage.RelPermalink!.TrimEnd('/');
                if (baseRel.Length == 0)
                {
                    baseRel = "/";
                }

                var registration = BuildRenderStateAccess.GetPaginateCollection(baseRel);
                var items = registration?.Items ?? listPage.Pages ?? [];
                var size = registration is { Size: > 0 } reg ? reg.Size : Math.Max(1, config.Paginate);
                if (items.Count == 0)
                {
                    size = 1;
                }

                OutputDirectoryEnsurer.Ensure(Path.GetDirectoryName(target)!);

                if (useTemplate)
                {
                    var rssCtx = new TemplateContext { Page = listPage, Site = siteContext };
                    var content = await _templateRenderer.RenderAsync("rss", rssCtx, ct);
                    await File.WriteAllTextAsync(target, content, ct);
                }
                else
                {
                    var sectionFeed = new FeedGenerator(feedOptions with { FeedPath = baseRel + "/index.xml" });
                    var sectionRss = sectionFeed.GenerateRss(items);
                    await File.WriteAllTextAsync(target, sectionRss, ct);
                }
            });
    }

    /// <summary>
    /// 首页 RSS 的产物名：**主名 <c>index.xml</c>**（Hugo v0.166 实测：首页 RSS 输出路径
    /// 就是 <c>/index.xml</c>，各 section 是 <c>{section}/index.xml</c>），
    /// <c>rss.xml</c> 作为 Flint 历史别名一并写出（老站点/工具可能直接引它）。
    /// 此前只写 <c>rss.xml</c> → 主题的 feed 链接
    /// <c>&lt;link rel="alternate" href="/index.xml"&gt;</c> 404（fixit 实测）
    /// </summary>
    private static async Task WriteRssAliasesAsync(
        BuildOptions options, string content, CancellationToken cancellationToken,
        string feedRootPath = "")
    {
        var root = string.IsNullOrEmpty(feedRootPath) ? options.OutputPath : feedRootPath;
        foreach (var name in new[] { "index.xml", "rss.xml" })
        {
            await File.WriteAllTextAsync(
                Path.Combine(root, name), content, cancellationToken);
        }
    }

    /// <summary>
    /// 输出写盘跳过（默认开启，2026-12-09 起）：渲染结果的 64 位 FNV-1a 哈希
    /// 与上轮记录一致、产物存在且 mtime/size 与记录一致时跳过写盘。
    /// 海量站点重复构建的主要成本是逐文件写 IRP，未变化页面本可完全免写。
    /// 跳过前同时校验产物 mtime/size（D42）：产物被外部改坏或替换后会被重写，
    /// 而不是永久保留坏文件
    /// </summary>
    private ContentCacheStore? _outputCacheStore;

    /// <summary>输出索引 blob 的魔数：与内容 blob 的 FLCONT1 隔离（B3.2 格式版本），
    /// 格式不符/损坏/旧版本一律按无索引处理（整站回退全量写盘）</summary>
    private const string OutputBlobMagic = "FLOTP2\n";

    /// <summary>输出索引条目的站点标识：跨站点共用缓存目录时不串用（B3.2）</summary>
    private ulong _outputCacheSiteHash;

    /// <summary>本轮构建实际产出（或其哈希未变）的条目，收尾时整体回写（掉队的旧条目自然淘汰）</summary>
    private ConcurrentBag<(string RelPath, ulong Hash, long Mtime, int Size)>? _outputCacheEntries;

    /// <summary>本轮是否有页面真正落盘（哈希不符/文件缺失）；全命中则零写盘</summary>
    private bool _outputCacheDirty;

    /// <summary>输出根的规范化前缀（相对路径键用；空串 = 输出缓存未启用）</summary>
    private string _outputCacheRoot = "";

    /// <summary>
    /// 初始化输出写盘跳过：默认开启（CachePath 由 CLI 按 `--no-cache` / `build.cache=false`
    /// 决定是否为 null）。--clean 下产物必被删除，跳过检查只会白付 stat，故整体绕过；
    /// 但本轮条目仍记录并在收尾回写，索引保持新鲜
    /// </summary>
    private void InitOutputCache(BuildOptions options)
    {
        _outputCacheStore = null;
        _outputCacheEntries = null;
        _outputCacheDirty = false;
        _outputCacheRoot = "";
        _outputCacheSiteHash = 0;

        if (string.IsNullOrEmpty(options.CachePath))
        {
            return;
        }

        Directory.CreateDirectory(options.CachePath);
        EnsureCacheGitignore(options.CachePath);

        // --clean：不装载旧索引（产物已删，读了也是全 miss），只记录新条目
        _outputCacheStore = options.CleanOutput
            ? new ContentCacheStore(OutputBlobMagic)
            : ContentCacheStore.Load(Path.Combine(options.CachePath, "output.blob"), OutputBlobMagic);
        _outputCacheEntries = [];
        _outputCacheRoot = OutputRootPrefix(options.OutputPath);
        _outputCacheSiteHash = ContentHashCache.ComputeHash64(
            System.Text.Encoding.UTF8.GetBytes(_outputCacheRoot));
    }

    /// <summary>
    /// 缓存目录自包含 .gitignore（内容 `*`）：不修改站点根 .gitignore，
    /// 用户 `git init` 后缓存不会出现在 git status 里
    /// </summary>
    private static void EnsureCacheGitignore(string cachePath)
    {
        var path = Path.Combine(cachePath, ".gitignore");
        if (!File.Exists(path))
        {
            try
            {
                File.WriteAllText(path, "*\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 缓存目录不可写不应放大为构建失败；下一轮会重试
            }
        }
    }

    /// <summary>
    /// 收尾回写输出条目（WriteOutputAsync 末尾调用，覆盖全部页面渲染点：
    /// 阶段 8/8.5/9 的 TryWriteRenderedPageNowAsync 都发生在它之前）。
    /// 条目集变化或有落盘才重写；写失败记 CACHE001 告警不阻断构建
    /// </summary>
    private void SaveOutputCacheIfDirty(BuildOptions options, ConcurrentBag<BuildWarning> warnings)
    {
        if (_outputCacheStore is null || _outputCacheEntries is null || string.IsNullOrEmpty(_outputCacheRoot))
        {
            return;
        }

        if (!_outputCacheDirty && _outputCacheStore.Count == _outputCacheEntries.Count)
        {
            return; // 全命中且条目集未变：零写盘
        }

        var blobPath = Path.Combine(options.CachePath!, "output.blob");
        var entries = _outputCacheEntries.Select(e =>
        {
            // payload = 站点标识(8) + 产物哈希(8) + 产物 mtime(8) + 产物 size(4)
            var payload = new byte[28];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(0, 8), _outputCacheSiteHash);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(8, 8), e.Hash);
            System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(16, 8), e.Mtime);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(24, 4), e.Size);
            return (e.RelPath, 0L, new ReadOnlyMemory<byte>(payload));
        });

        try
        {
            _outputCacheStore.Save(blobPath, entries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add(new BuildWarning
            {
                WarningCode = "CACHE001",
                Message = $"输出缓存写入失败（不影响本次构建产物，下次构建将全量落盘）: {ex.Message}",
                FilePath = blobPath
            });
        }
    }

    /// <summary>
    /// 渲染即写盘（T4.1）：页面渲染完成后由渲染线程直接落盘（normalize 前移到此），
    /// 消除"全部渲染完才开始写盘"的阶段分割——渲染尾部的 CPU 时间与磁盘 IO 重叠。
    /// <paramref name="rendered"/> 的 Content 落盘后置空（收集列表只留统计信息，
    /// 万页站点不再驻留全部 HTML）。重复路径以 TryAdd 先到者胜（先完成渲染者），
    /// 正常站点无重复路径，产物顺序完全确定
    /// </summary>
    /// <returns>是否由本次调用赢得写入权（去重败者 false）</returns>
    private async Task<bool> TryWriteRenderedPageNowAsync(RenderedPage rendered, CancellationToken ct)
    {
        if (!_writtenPaths.TryAdd(rendered.OutputPath, 0))
        {
            rendered.Content = "";
            return false;
        }

        // html 产物对齐 Go html/template 的 void 元素序列化（/> 剥斜杠）
        var isHtml = rendered.OutputPath.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
        var content = isHtml ? HtmlOutputNormalizer.Normalize(rendered.Content) : rendered.Content;
        // --minify 的 HTML 层：Normalize 后、输出缓存哈希前——minify 进哈希，
        // 未变化跳写盘的判定与真实落盘内容保持一致。保护版 MinifyHtml 不动
        // pre/textarea/script/style 内部空白（模板函数路径 minify 同源受益）
        if (isHtml && _minifyHtml)
        {
            content = BuiltinTemplateFunctions.MinifyHtml(content);
        }

        // 输出写盘跳过：哈希与上轮一致、产物 mtime/size 与记录一致 → 免写
        // （含免建目录）。FileInfo 的一次 stat 同时给出存在性/mtime/size，
        // 全变更构建走不到这里，零额外成本
        ulong hash = 0;
        string relOut = "";
        var cacheEnabled = _outputCacheStore is not null && _outputCacheEntries is not null;
        if (cacheEnabled)
        {
            hash = ContentHashCache.ComputeHash64(System.Text.Encoding.UTF8.GetBytes(content));
            relOut = ContentCacheRelPath(rendered.OutputPath, _outputCacheRoot);
            var info = new FileInfo(rendered.OutputPath);
            var unchanged = _outputCacheStore!.TryGetByPath(relOut, out var prev) &&
                            prev.Length == 28 &&
                            System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(prev.Span[..8]) == _outputCacheSiteHash &&
                            System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(prev.Span[8..16]) == hash &&
                            info.Exists &&
                            System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(prev.Span[16..24]) == info.LastWriteTimeUtc.Ticks &&
                            System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(prev.Span[24..28]) == (int)info.Length;
            if (unchanged)
            {
                _outputCacheEntries!.Add((relOut, hash, info.LastWriteTimeUtc.Ticks, (int)info.Length));
                rendered.Content = "";
                return true; // 未变化：跳过写盘（产物已存在且未外部修改）
            }
            _outputCacheDirty = true;
        }

        var dir = Path.GetDirectoryName(rendered.OutputPath);
        // 热重建快速路径：目录大概率已存在，写优先；缺目录由写入路径补建重试。
        // 冷构建（输出根不存在或被 --clean 清过）仍走预建，避免每页一次异常
        if (!string.IsNullOrEmpty(dir) && !OutputDirectoryEnsurer.PreferWriteFirst)
        {
            OutputDirectoryEnsurer.Ensure(dir);
        }
        await WriteFileWithRetryAsync(rendered.OutputPath, content, ct);
        rendered.Content = "";

        if (cacheEnabled)
        {
            // 写盘后回读 mtime/size 记录进索引：下一轮跳过校验据此判断
            // "产物未被外部改动"，任一不符即重写（D42）
            var written = new FileInfo(rendered.OutputPath);
            _outputCacheEntries!.Add((relOut, hash, written.LastWriteTimeUtc.Ticks, (int)written.Length));
        }
        return true;
    }

    private async Task WriteOutputAsync(
        List<RenderedPage> pages,
        List<RenderedPage> taxonomyPages,
        List<ProcessedAsset> assets,
        BuildOptions options,
        ConcurrentBag<BuildWarning> warnings,
        CancellationToken cancellationToken)
    {
        // 确保输出目录存在
        OutputDirectoryEnsurer.Ensure(options.OutputPath);

        // T4.1 起 HTML 页面在渲染点即写盘（渲染/写盘重叠），本方法只剩资产写入；
        // pages/taxonomyPages 参数保留以兼容调用方统计口径（内容已在渲染点置空）
        _ = pages; _ = taxonomyPages;

        // 优化：并行写入资源（去重以避免并发写入同一文件）
        // 资源产物路径由 ProcessAssetsAsync 统一计算（含 static 剥前缀），
        // 此处仅解析为绝对输出路径（已是绝对路径时直接采用）
        var uniqueAssets = assets
            .GroupBy(a => ResolveAssetOutputPath(a.OutputPath, options.OutputPath))
            .Select(g => g.First())
            // 目录形态输出路径（无文件名，如模板产物名仅空白产生的 "assets/"）不可作为
            // 文件写入——写盘会抛 DirectoryNotFoundException 并中断整次构建。此类条目
            // 无有效载荷，直接排除（上游 TemplateResourceFunctions.Track 已挡一层，
            // 此处是不依赖调用链的第二道防线）
            .Where(a => Path.GetFileName(a.OutputPath).Length > 0)
            .ToArray();

        await Parallel.ForEachAsync(
            uniqueAssets,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Environment.ProcessorCount,
                CancellationToken = cancellationToken
            },
            async (asset, ct) =>
            {
                // 资产索引命中（B2.7）：产物已存在且未变化，跳过全部 IO
                if (asset.AlreadyOnDisk)
                {
                    return;
                }

                var outputPath = ResolveAssetOutputPath(asset.OutputPath, options.OutputPath);
                var dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    OutputDirectoryEnsurer.Ensure(dir);
                }
                // 添加重试逻辑以处理文件访问冲突
                await WriteBytesWithRetryAsync(outputPath, asset.Content, ct);
                // 写盘后补齐索引的产物 mtime/size，下一轮据此跳过
                UpdateAssetOutputInIndex(asset.SourcePath, outputPath);
            });

        // 资产索引收尾回写（索引体积为每资产 ~150 字节）
        SaveAssetIndex(warnings);

        // 输出写盘跳过的收尾：全部页面渲染点（阶段 8/8.5/9）都已在它之前
        // 完成，此处整体回写条目（含本次未变化而免写的页——其条目保持有效）
        SaveOutputCacheIfDirty(options, warnings);
    }

    /// <summary>
    /// 资源产物输出路径解析：已是绝对路径（ProcessAssetsAsync 统一计算的结果）直接采用，
    /// 否则按输出根拼接（兼容旧形态的调用方）
    /// </summary>
    private static string ResolveAssetOutputPath(string assetOutputPath, string outputRoot)
    {
        return Path.IsPathRooted(assetOutputPath)
            ? assetOutputPath
            : Path.Combine(outputRoot, assetOutputPath.TrimStart('/', '\\'));
    }

    /// <summary>
    /// 带重试的文件写入（处理文件访问冲突）。
    /// **同步写**（2026-10-22）：NTFS 内部本就串行化小文件写入，async 的
    /// overlapped IRP 只增加内核完成通知开销、不带来真实吞吐重叠；双二进制
    /// 交错 A/B（10 轮，同站点同机）sync 中位 652.5ms vs async 667.9ms
    /// （首批安静机器 -8.8%），与 HOTSPOTS §3 微基准「同步写快约 4%」
    /// 方向一致。取消语义不受影响：写入本身 μs 级，重试等待仍走 ct
    /// </summary>
    private static async Task WriteFileWithRetryAsync(string path, string content, CancellationToken ct, int maxRetries = 3)
    {
        for (var i = 0; i < maxRetries; i++)
        {
            try
            {
                // 编码后走 RandomAccess 直写（2026-11-19 写盘轮微基准：500×50KB
                // 交错 5 轮中位，WriteAllText 129.0ms vs GetBytes+RandomAccess
                // 95.6ms，-26%——文本封装层的 StreamWriter/编码器管线被绕过，
                // 只保留一次 UTF-8 编码 + 单次 WriteFile 系统调用）
                WriteViaRandomAccess(path, System.Text.Encoding.UTF8.GetBytes(content));
                return;
            }
            catch (DirectoryNotFoundException)
            {
                // 热重建快速路径的兜底：该页目录未预建（新增页面/新建分区目录）。
                // 缺目录是确定性状态而非暂态冲突——补建后立即重试一次，不进退避；
                // 再失败直接抛出（DirectoryNotFoundException 派生自 IOException，
                // 必须排在下面的暂态重试分支之前）
                OutputDirectoryEnsurer.Ensure(Path.GetDirectoryName(path));
                WriteViaRandomAccess(path, System.Text.Encoding.UTF8.GetBytes(content));
                return;
            }
            catch (IOException) when (i < maxRetries - 1)
            {
                // 等待一小段时间后重试
                await Task.Delay(10 * (i + 1), ct);
            }
        }
    }

    /// <summary>
    /// 带重试的字节写入（处理文件访问冲突）。同步写的机制同
    /// <see cref="WriteFileWithRetryAsync"/>（资产路径同属 NTFS 小文件写入）。
    /// 接收 ReadOnlyMemory：资产产物（图片可达 MB 级）免 ToArray 整块复制
    /// </summary>
    private static async Task WriteBytesWithRetryAsync(string path, ReadOnlyMemory<byte> content, CancellationToken ct, int maxRetries = 3)
    {
        for (var i = 0; i < maxRetries; i++)
        {
            try
            {
                WriteViaRandomAccess(path, content.Span);
                return;
            }
            catch (IOException) when (i < maxRetries - 1)
            {
                // 等待一小段时间后重试
                await Task.Delay(10 * (i + 1), ct);
            }
        }
    }

    /// <summary>
    /// RandomAccess 直写：File.OpenHandle（单次 CreateFile）+ 单次 WriteFile +
    /// 句柄释放，跳过 FileStream 的缓冲策略封装（微基准比 WriteAllBytes 快
    /// 4.8%、比 WriteAllText 快 26%，见 WriteFileWithRetryAsync 注释）
    /// </summary>
    private static void WriteViaRandomAccess(string path, ReadOnlySpan<byte> content)
    {
        using var handle = File.OpenHandle(path, FileMode.Create, FileAccess.Write, FileShare.Read, FileOptions.None);
        RandomAccess.Write(handle, content, 0);
    }

    /// <summary>
    /// 输出根规范化缓存：GetFullPath 是纯函数（同输入恒同输出）。原实现每页
    /// 输出路径计算都重算一次（万页站点 = 2 万次 GetFullPath + 分配）——
    /// 缓存键为输出路径本身，量级为每构建 1-2 个，跨构建驻留无害
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> OutputRootCache =
        new(StringComparer.Ordinal);

    /// <summary>输出根的规范化前缀形式（带尾分隔符，供越界校验的 StartsWith）</summary>
    private static string OutputRootPrefix(string outputPath) =>
        OutputRootCache.TryGetValue(outputPath, out var cached)
            ? cached
            : OutputRootCache.GetOrAdd(outputPath, static p =>
                Path.GetFullPath(p)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar);

    /// <summary>按输出格式计算输出路径：非 html 格式用其 BaseName+Extension（index.json 等）</summary>
    private static string GetOutputPathForFormat(
        string relPermalink, Site.OutputFormat format, string outputPath)
    {
        if (format.Name == "html")
        {
            return GetOutputPath(relPermalink, outputPath);
        }

        // 目录形态 permalink → /x/index.json；文件形态 → /x.json
        var rel = relPermalink.TrimEnd('/');
        if (rel.Length == 0)
        {
            return Path.Combine(outputPath, format.BaseName + format.Extension);
        }
        // rel 源自 permalink（用户可控），与 GetOutputPath 同样做越界护栏
        // （补尾分隔符防兄弟目录前缀误判）
        var relPath = rel.TrimStart('/');
        // 文件形态 permalink（"/:title.html" → "foo.html"）：先剥 .html 再拼格式名，
        // 否则产出 foo.html\index.json 目录，与 html 输出的同名文件冲突
        if (relPath.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            relPath = relPath[..^5];
        }
        var combined = Path.Combine(outputPath, relPath, format.BaseName + format.Extension);
        // B5.7：段校验替代 GetFullPath 前缀校验（零规范化开销，语义等价）
        EnsureOutputRelativeSafe(relPath, relPermalink);
        return combined;
    }

    /// <summary>站点优先、主题回退的辅助模板文件查找（如 robots.txt）</summary>
    private static string? FindAuxTemplateFile(string sourcePath, SiteConfig config, string fileName)
    {
        var layoutDirName = string.IsNullOrEmpty(config.LayoutDir) ? "layouts" : config.LayoutDir;
        // FLUID-MIGRATION-PLAN P3-3：辅助模板双形态——字面名（robots.txt，
        // Scriban 语法）与 .liquid 变体（robots.liquid，Fluid 语法）。
        // 站点 .liquid 优先于主题字面名（站点覆盖语义），站点内 .liquid 与字面名
        // 并存时取 .liquid（新站点主力形态）
        var liquidVariant = Path.GetFileNameWithoutExtension(fileName) + ".liquid";
        foreach (var themeName in config.ThemeNames.Reverse())
        {
            foreach (var name in new[] { liquidVariant, fileName })
            {
                var candidate = Path.Combine(sourcePath, "themes", themeName, layoutDirName, name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }
        foreach (var name in new[] { liquidVariant, fileName })
        {
            var siteCandidate = Path.Combine(sourcePath, layoutDirName, name);
            if (File.Exists(siteCandidate))
            {
                return siteCandidate;
            }
        }
        return null;
    }

    /// <summary>**文件形态**辅助输出的落盘路径（robots.txt 这类非页面产物）：
    /// RelPermalink 即输出文件的相对路径，不再补 <c>index.html</c>（GetOutputPath
    /// 会把 <c>/robots.txt</c> 解析成目录 <c>robots.txt/index.html</c>，写出时报
    /// "找不到路径的一部分"——ananke/bearblog 带 robots.txt 模板时实测）</summary>
    private static string GetFileFormOutputPath(string relPermalink, string outputPath)
    {
        var path = relPermalink.TrimStart('/');
        var combined = Path.Combine(outputPath, path);
        EnsureOutputRelativeSafe(path, relPermalink);
        return combined;
    }

    /// <summary>
    /// 输出相对路径段校验（B5.7）：拒绝绝对路径与 ".." 段。与"GetFullPath 后
    /// StartsWith 输出根"等价——无 ".." 段的非 rooted 相对路径不可能逃逸输出根，
    /// 但省掉每次写盘一次路径规范化。".." 快筛保证合法路径零分配
    /// </summary>
    private static void EnsureOutputRelativeSafe(string relativePath, string originalPermalink)
    {
        if (Path.IsPathRooted(relativePath))
        {
            throw new InvalidOperationException($"页面输出路径逃逸输出目录，已拒绝: {originalPermalink}");
        }
        if (!relativePath.Contains("..", StringComparison.Ordinal))
        {
            return;
        }
        foreach (var segment in relativePath.Split('/', '\\'))
        {
            if (segment == "..")
            {
                throw new InvalidOperationException($"页面输出路径逃逸输出目录，已拒绝: {originalPermalink}");
            }
        }
    }

    private static string GetOutputPath(string relPermalink, string outputPath)
    {
        var path = relPermalink.TrimStart('/');
        if (path.Length == 0)
        {
            // 首页 "/"：TrimStart 后为空串。Path.Combine(output, "") 返回 output 自身，
            // 而把 "/" 直接参与 Combine 会因根路径语义返回盘根
            return Path.Combine(outputPath, "index.html");
        }
        if (path.EndsWith('/'))
        {
            path += "index.html";
        }
        else if (!path.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            path += "/index.html";
        }

        // permalink 里的 slug 源自 front matter（用户可控），含 ".." 时会写出输出目录之外——
        // 段校验 fail loud（B5.7：替代 GetFullPath 前缀校验，零路径规范化）
        var combined = Path.Combine(outputPath, path);
        EnsureOutputRelativeSafe(path, relPermalink);
        return combined;
    }

    private static string GetMediaType(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext switch
        {
            // 文本类（A3 后 static/ 直通输出根，文本类型必须正确而非 octet-stream）
            ".css" => "text/css",
            ".js" or ".mjs" => "application/javascript",
            ".json" => "application/json",
            ".html" or ".htm" => "text/html",
            ".xml" => "application/xml",
            ".txt" => "text/plain",
            ".md" => "text/markdown",
            ".csv" => "text/csv",
            ".yml" or ".yaml" => "text/yaml",
            ".toml" => "text/plain",
            ".map" => "application/json",
            // 图像
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".webp" => "image/webp",
            ".avif" => "image/avif",
            ".ico" => "image/x-icon",
            ".bmp" => "image/bmp",
            // 字体
            ".woff" => "font/woff",
            ".woff2" => "font/woff2",
            ".ttf" => "font/ttf",
            ".otf" => "font/otf",
            ".eot" => "application/vnd.ms-fontobject",
            // 文档与音视频
            ".pdf" => "application/pdf",
            ".zip" => "application/zip",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            ".mp3" => "audio/mpeg",
            ".ogg" => "audio/ogg",
            ".wasm" => "application/wasm",
            _ => "application/octet-stream"
        };
    }

    /// <summary>
    /// 辅助输出（主题兼容批次一）：front matter aliases 重定向页、404 模板、robots.txt 模板。
    /// 全部为可选能力——模板不存在/页面未声明别名时零产出
    /// </summary>
    private async Task GenerateAuxiliaryOutputsAsync(
        List<PageContext> pages,
        SiteContext siteContext,
        SiteConfig config,
        BuildOptions options,
        CancellationToken cancellationToken)
    {
        // 1. aliases 重定向页（Hugo front matter aliases 语义）：每个别名路径产出
        //    meta-refresh 页面，指向页面真实 Permalink；路径逃逸的别名跳过。
        //    **并行写盘**（2026-10-21 性能优化：aliases 无数据依赖，可并行）
        //    按目标路径去重：两个页面声明同一 alias、或 alias 撞上已渲染页面时，
        //    并发写同一文件会抛 IOException（同目录 feed 写盘实测过 being used
        //    by another process）或产出去向不确定的重定向页。先到者胜并可预测
        //    （pages 顺序稳定），已由页面写入的路径不再被 alias 覆盖。
        var aliasTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var aliasTasks = new List<Task>();
        foreach (var page in pages.Where(p => p.Aliases is { Count: > 0 }))
        {
            foreach (var alias in page.Aliases!)
            {
                var aliasOutput = ResolveAliasOutputPath(alias, options.OutputPath);
                if (aliasOutput is null)
                {
                    continue;
                }
                if (!aliasTargets.Add(aliasOutput) || _writtenPaths.ContainsKey(aliasOutput))
                {
                    continue;
                }
                OutputDirectoryEnsurer.Ensure(Path.GetDirectoryName(aliasOutput)!);
                // permalink 源自 front matter slug（用户可控）：属性与文本都编码，
                // 防 slug 含引号/尖括号时逃逸出属性（B2，R1 审计 HYG-B2）
                var encPermalink = System.Net.WebUtility.HtmlEncode(page.Permalink);
                var redirect = "<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\">" +
                    $"<title>{System.Net.WebUtility.HtmlEncode(page.Title)}</title>" +
                    $"<link rel=\"canonical\" href=\"{encPermalink}\">" +
                    $"<meta http-equiv=\"refresh\" content=\"0; url={encPermalink}\">" +
                    $"</head><body>Redirecting to <a href=\"{encPermalink}\">{encPermalink}</a></body></html>\n";
                aliasTasks.Add(File.WriteAllTextAsync(aliasOutput, redirect, cancellationToken));
            }
        }
        if (aliasTasks.Count > 0)
        {
            await Task.WhenAll(aliasTasks);
        }

        // 2. 404 模板（layouts/404.html 存在时渲染输出 404.html）
        //    空文件例外：Hugo v0.166 实测 0 字节的 404 模板**不产出** 404.html
        //（monochrome 的 layouts/404.html 正是 0 字节；而同样 0 字节的
        //  `_default/single.html`/`_partials/x.html` Hugo 照用作模板）
        if (_templateRenderer.TemplateExists("404") && !_templateRenderer.TemplateFileIsEmpty("404"))
        {
            var notFoundPage = new PageContext
            {
                Title = "404 Page not found",
                Content = "",
                Permalink = config.BaseURL.TrimEnd('/') + "/404.html",
                // 子路径构建时 rel 带前缀，输出才能落到 /<主题>/404.html
                RelPermalink = Templates.TemplateResource.BasePathOf(config.BaseURL) + "/404.html",
                Date = DateTimeOffset.MinValue,
                Tags = [],
                Categories = [],
                WordCount = 0,
                ReadingTime = TimeSpan.Zero,
                Type = "page"
            };
            var ctx = new TemplateContext { Page = notFoundPage, Site = siteContext };
            var html = await _templateRenderer.RenderAsync("404", ctx, cancellationToken);
            var notFoundOutput = GetFileFormOutputPath(notFoundPage.RelPermalink, options.OutputPath);
            // 子路径构建时输出目录（<out>/<sub>/）可能还没有任何页面写过——
            // 无内容的站点 404 也会产出（Hugo 语义），先建目录再写
            OutputDirectoryEnsurer.Ensure(Path.GetDirectoryName(notFoundOutput)!);
            await File.WriteAllTextAsync(notFoundOutput, html, cancellationToken);
        }

        // 3. robots.txt 模板（layouts/robots.txt 站点优先、主题回退）。
        // 文件直读+模板渲染（模板查找链只扫 .html，不覆盖 .txt 形态）
        var robotsSrc = FindAuxTemplateFile(options.SourcePath, config, "robots.txt");
        if (robotsSrc is not null)
        {
            var robotsPage = new PageContext
            {
                Title = "robots",
                Content = "",
                Permalink = config.BaseURL.TrimEnd('/') + "/robots.txt",
                // 子路径构建时 rel 带前缀，输出才能落到 /<主题>/robots.txt
                RelPermalink = Templates.TemplateResource.BasePathOf(config.BaseURL) + "/robots.txt",
                Date = DateTimeOffset.MinValue,
                Tags = [],
                Categories = [],
                WordCount = 0,
                ReadingTime = TimeSpan.Zero,
                Type = "page"
            };
            var ctx = new TemplateContext { Page = robotsPage, Site = siteContext };
            var txt = await _templateRenderer.RenderTemplateFileAsync(robotsSrc, ctx, cancellationToken);
            // 文件形态输出：RelPermalink 即落盘相对路径（不补 index.html）
            var robotsOutput = GetFileFormOutputPath(robotsPage.RelPermalink, options.OutputPath);
            OutputDirectoryEnsurer.Ensure(Path.GetDirectoryName(robotsOutput)!);
            await File.WriteAllTextAsync(robotsOutput, txt, cancellationToken);
        }
        else
        {
            // 无模板时的零配置默认（超越点：Hugo 需 enableRobotsTXT 配置 + 模板）：
            // 全量允许 + sitemap 指向行（sitemap 被 disableKinds 禁用时省略 Sitemap 行）
            var sitemapOn = !config.DisableKinds.Contains("sitemap", StringComparer.OrdinalIgnoreCase);
            var robotsRel = Templates.TemplateResource.BasePathOf(config.BaseURL) + "/robots.txt";
            var defaultRobots = sitemapOn
                ? $"User-agent: *\nAllow: /\n\nSitemap: {config.BaseURL.TrimEnd('/')}/sitemap.xml\n"
                : "User-agent: *\nAllow: /\n";
            var defaultOutput = GetFileFormOutputPath(robotsRel, options.OutputPath);
            OutputDirectoryEnsurer.Ensure(Path.GetDirectoryName(defaultOutput)!);
            await File.WriteAllTextAsync(defaultOutput, defaultRobots, cancellationToken);
        }
    }

    /// <summary>
    /// 别名 → 输出路径（目录形态 index.html）；路径逃逸（越出输出根）返回 null
    /// </summary>
    private static string? ResolveAliasOutputPath(string alias, string outputRootPath)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            return null;
        }
        var rel = alias.Trim().TrimStart('/');
        if (rel.Length == 0)
        {
            return null;
        }
        if (rel.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            rel = rel[..^5];
        }
        var combined = Path.Combine(outputRootPath, rel.Replace('/', Path.DirectorySeparatorChar), "index.html");
        var outputRoot = OutputRootPrefix(outputRootPath);
        if (!Path.GetFullPath(combined).StartsWith(outputRoot, StringComparison.OrdinalIgnoreCase))
        {
            return null; // 逃逸拒绝
        }
        return combined;
    }

}