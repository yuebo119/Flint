// Flint 静态站点生成器
// 分类陈旧清理（B1.4 / D07）：删除最后一篇带某 tag 的文章后 /tags/x/ 必须消失。
// 修复前增量路径只重产受影响词条，从不删除消失词条页。
// 分页缩减清理同用集合差实现（BuildPaginationOutputSet），但 term 页在测试站点
// 未触发 Scriban .Paginate 登记（登记 key 与查询 key 不一致，属既有缺陷），
// 分页产物路径无法在单测里稳定构造——该分支暂无独立锁定测试。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait
#pragma warning disable CA2000 // 测试代码不需要处理 Dispose

using Flint.Core.Abstractions;
using Flint.Core.Assets;
using Flint.Core.Configuration;
using Flint.Core.Content;
using Flint.Core.Models;
using Flint.Core.Site;
using Flint.Core.Templates;
using Xunit;

namespace Flint.Core.Tests.Site;

/// <summary>增量构建的分类页/分页页陈旧清理</summary>
public sealed class IncrementalTaxonomyCleanupTests : IDisposable
{
    private readonly string _siteDir;
    private readonly string _outputDir;

    public IncrementalTaxonomyCleanupTests()
    {
        _siteDir = Path.Combine(Path.GetTempPath(), $"Flint-tax-clean-{Guid.NewGuid():N}");
        _outputDir = Path.Combine(_siteDir, "public");
        Directory.CreateDirectory(_siteDir);
        CreateSite();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_siteDir))
            {
                Directory.Delete(_siteDir, recursive: true);
            }
        }
        catch
        {
            // 忽略清理错误
        }
        GC.SuppressFinalize(this);
    }

    private void CreateSite()
    {
        File.WriteAllText(Path.Combine(_siteDir, "Flint.toml"), """
            baseURL = "https://example.com/"
            title = "分类清理测试"
            paginate = 1

            [taxonomies]
              tag = "tags"
            """);

        Directory.CreateDirectory(Path.Combine(_siteDir, "content"));
        var layouts = Path.Combine(_siteDir, "layouts");
        Directory.CreateDirectory(layouts);
        Directory.CreateDirectory(Path.Combine(layouts, "_default"));
        File.WriteAllText(Path.Combine(layouts, "index.liquid"), "<h1>{{ site.title }}</h1>");
        File.WriteAllText(Path.Combine(layouts, "_default", "single.liquid"),
            "<article>{{ page.title }}</article>");
        // term 页调用 paginate 才产出 /page/N/（Hugo 语义）
        File.WriteAllText(Path.Combine(layouts, "_default", "term.html"),
            "<h2>{{ page.title }}</h2>{{ $p = page.paginate site.regular_pages 1 }}");
        File.WriteAllText(Path.Combine(layouts, "_default", "taxonomy.html"),
            "<h2>{{ page.title }}</h2>");

        // 6 篇 tag=alpha（paginate=1 → 6 页）+ 1 篇 tag=beta
        for (var i = 1; i <= 6; i++)
        {
            WritePost($"alpha{i}", "alpha");
        }
        WritePost("beta1", "beta");
    }

    private void WritePost(string name, string tag) =>
        File.WriteAllText(Path.Combine(_siteDir, "content", $"{name}.md"), $"""
            +++
            title = "{name}"
            date = 2026-01-0{name.Length % 9 + 1}T00:00:00Z
            tags = ["{tag}"]
            +++

            正文 {name}。
            """);

    private SiteBuilder CreateBuilder() =>
        new(
            new ContentParser(),
            new FluidTemplateRenderer(Path.Combine(_siteDir, "layouts"), "https://example.com"),
            new StubAssetPipeline(_siteDir, _outputDir),
            new ConfigLoader());

    private BuildOptions CreateOptions() => new()
    {
        SourcePath = _siteDir,
        OutputPath = _outputDir,
        Parallelism = 1
    };

    private string OutPath(string relative) => Path.Combine(_outputDir, relative);

    [Fact]
    public async Task 删除最后一条标签文章后词条页消失()
    {
        var builder = CreateBuilder();
        var options = CreateOptions();

        var full = await builder.BuildAsync(options);
        Assert.True(full.Success, string.Join(" | ", full.Errors.Select(e => e.Message)));
        Assert.True(File.Exists(OutPath(Path.Combine("tags", "beta", "index.html"))));

        // 删除 beta 唯一文章 → 增量收到该路径（File.Exists=false 走删除分支）
        var betaPath = Path.Combine(_siteDir, "content", "beta1.md");
        File.Delete(betaPath);
        var incremental = await builder.IncrementalBuildAsync(options, [betaPath]);

        Assert.True(incremental.Success, string.Join(" | ", incremental.Errors.Select(e => e.Message)));
        Assert.False(File.Exists(OutPath(Path.Combine("tags", "beta", "index.html"))),
            "删除最后一篇带 beta 标签的文章后 /tags/beta/ 应消失");
        // alpha 词条页不受影响
        Assert.True(File.Exists(OutPath(Path.Combine("tags", "alpha", "index.html"))));
    }

    [Fact]
    public async Task 分页缩减后多余分页页被清理()
    {
        var builder = CreateBuilder();
        var options = CreateOptions();

        var full = await builder.BuildAsync(options);
        Assert.True(full.Success, string.Join(" | ", full.Errors.Select(e => e.Message)));

        // 手工放置上轮分页产物（模拟"数据曾有 6 页、模板确实产出过分页"的状态）：
        // term 页 .Paginate 的产出路径在测试站点不可稳定触发（模板驱动），
        // 清理逻辑的验证不依赖产出端
        for (var n = 2; n <= 6; n++)
        {
            var dir = OutPath(Path.Combine("tags", "alpha", "page", n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "index.html"), $"page {n}");
        }

        // 删 3 篇 → 当前数据只剩 3 页；page/4..6 必须被清理
        var removed = new List<string>();
        for (var i = 4; i <= 6; i++)
        {
            var path = Path.Combine(_siteDir, "content", $"alpha{i}.md");
            File.Delete(path);
            removed.Add(path);
        }
        var incremental = await builder.IncrementalBuildAsync(options, removed);

        Assert.True(incremental.Success, string.Join(" | ", incremental.Errors.Select(e => e.Message)));
        Assert.False(File.Exists(OutPath(Path.Combine("tags", "alpha", "page", "4", "index.html"))),
            "分页缩减后 /page/4/ 应删除");
        Assert.False(File.Exists(OutPath(Path.Combine("tags", "alpha", "page", "6", "index.html"))),
            "分页缩减后 /page/6/ 应删除");
        // 保留范围内不受影响
        Assert.True(File.Exists(OutPath(Path.Combine("tags", "alpha", "page", "2", "index.html"))));
    }

    private sealed class StubAssetPipeline : Flint.Core.Abstractions.IAssetPipeline
    {
        private readonly string _sourceRoot;
        private readonly string _outputRoot;

        public StubAssetPipeline(string sourceRoot, string outputRoot)
        {
            _sourceRoot = sourceRoot;
            _outputRoot = outputRoot;
        }

        public ValueTask<Flint.Core.Models.ProcessedAsset> ProcessAsync(
            Flint.Core.Models.AssetFile asset, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new Flint.Core.Models.ProcessedAsset
            {
                OutputPath = Path.Combine(_outputRoot, Path.GetRelativePath(_sourceRoot, asset.SourcePath)),
                SourcePath = asset.SourcePath,
                Content = asset.Content,
                MediaType = asset.MediaType,
                ContentHash = "test-hash"
            });

        public async ValueTask<IReadOnlyList<Flint.Core.Models.ProcessedAsset>> ProcessBatchAsync(
            IReadOnlyList<Flint.Core.Models.AssetFile> assets, CancellationToken cancellationToken)
        {
            var results = new List<Flint.Core.Models.ProcessedAsset>();
            foreach (var asset in assets)
            {
                results.Add(await ProcessAsync(asset, cancellationToken).ConfigureAwait(false));
            }
            return results;
        }

        public async IAsyncEnumerable<Flint.Core.Models.ProcessedAsset> ProcessStreamAsync(
            IAsyncEnumerable<Flint.Core.Models.AssetFile> assets,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var asset in assets.WithCancellation(cancellationToken))
            {
                yield return await ProcessAsync(asset, cancellationToken);
            }
        }
    }
}
