// Flint 静态站点生成器
// data/i18n 快照（B6.1/B6.3）：目录文件指纹未变时复用上轮解析结果，
// 指纹变化（改文件/增删文件）必须失效并读到新内容。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait
#pragma warning disable CA2000 // 测试代码不需要处理 Dispose

using Flint.Core.Abstractions;
using Flint.Core.Configuration;
using Flint.Core.Content;
using Flint.Core.Models;
using Flint.Core.Site;
using Flint.Core.Templates;
using Xunit;

namespace Flint.Core.Tests.Site;

/// <summary>data 与 i18n 快照的失效语义</summary>
public sealed class SiteDataSnapshotTests : IDisposable
{
    private readonly string _siteDir;
    private readonly string _outputDir;

    public SiteDataSnapshotTests()
    {
        _siteDir = Path.Combine(Path.GetTempPath(), $"Flint-snap-{Guid.NewGuid():N}");
        _outputDir = Path.Combine(_siteDir, "public");
        Directory.CreateDirectory(_siteDir);
        Directory.CreateDirectory(Path.Combine(_siteDir, "content"));
        Directory.CreateDirectory(Path.Combine(_siteDir, "data"));
        var layouts = Path.Combine(_siteDir, "layouts");
        Directory.CreateDirectory(layouts);
        File.WriteAllText(Path.Combine(_siteDir, "Flint.toml"),
            "baseURL = \"https://example.com/\"\ntitle = \"Snap\"\nlanguageCode = \"zh-cn\"\n");
        File.WriteAllText(Path.Combine(_siteDir, "content", "p1.md"),
            "+++\ntitle = \"P1\"\ndate = 2026-01-01T00:00:00Z\n+++\n\n正文。\n");
        File.WriteAllText(Path.Combine(layouts, "index.liquid"),
            "<p>data={{ site.data.siteinfo.name }}</p><p>i18n={{ \"hello\" | i18n }}</p>");
        Directory.CreateDirectory(Path.Combine(layouts, "_default"));
        File.WriteAllText(Path.Combine(layouts, "_default", "single.liquid"), "<article>{{ page.title }}</article>");
        Directory.CreateDirectory(Path.Combine(_siteDir, "i18n"));
        File.WriteAllText(Path.Combine(_siteDir, "i18n", "zh-cn.toml"), "hello = \"你好\"\n");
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

    [Fact]
    public async Task 同实例重复构建复用快照且数据变化后失效()
    {
        var builder = CreateBuilder();
        var options = CreateOptions();
        File.WriteAllText(Path.Combine(_siteDir, "data", "siteinfo.yaml"), "name: v1\n");

        var first = await builder.BuildAsync(options);
        Assert.True(first.Success, string.Join(" | ", first.Errors.Select(e => e.Message)));
        var page = Path.Combine(_outputDir, "index.html");
        Assert.Contains("data=v1", File.ReadAllText(page), StringComparison.Ordinal);
        Assert.Contains("i18n=你好", File.ReadAllText(page), StringComparison.Ordinal);

        // 第二轮：指纹一致，走快照；结果必须与第一轮一致
        var second = await builder.BuildAsync(options);
        Assert.True(second.Success);
        Assert.Contains("data=v1", File.ReadAllText(page), StringComparison.Ordinal);

        // 改 data 与 i18n：指纹变化必须失效
        File.WriteAllText(Path.Combine(_siteDir, "data", "siteinfo.yaml"), "name: v2\n");
        File.WriteAllText(Path.Combine(_siteDir, "i18n", "zh-cn.toml"), "hello = \"您好\"\n");
        var third = await builder.BuildAsync(options);
        Assert.True(third.Success);
        var final = File.ReadAllText(page);
        Assert.Contains("data=v2", final, StringComparison.Ordinal);
        Assert.Contains("i18n=您好", final, StringComparison.Ordinal);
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
