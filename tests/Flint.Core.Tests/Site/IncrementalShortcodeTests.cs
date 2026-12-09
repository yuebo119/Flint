// Flint 静态站点生成器
// 短代码重注册（B1.2 / D05）：短代码在解析期展开，已解析内容不会自动重跑。
// 修复前增量路径不重注册短代码、也不把 layouts/shortcodes 视为全局输入——
// watch 下改短代码模板后页面输出不变，直到重启。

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

/// <summary>短代码文件变更后的增量重注册与重解析</summary>
public sealed class IncrementalShortcodeTests : IDisposable
{
    private readonly string _siteDir;
    private readonly string _outputDir;

    public IncrementalShortcodeTests()
    {
        _siteDir = Path.Combine(Path.GetTempPath(), $"Flint-shortcode-{Guid.NewGuid():N}");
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
            title = "短代码测试"
            """);

        Directory.CreateDirectory(Path.Combine(_siteDir, "content"));
        File.WriteAllText(Path.Combine(_siteDir, "content", "p1.md"), """
            +++
            title = "P1"
            date = 2026-01-01T00:00:00Z
            +++

            前 {{< note text="v1" >}} 后。
            """);

        var layouts = Path.Combine(_siteDir, "layouts");
        Directory.CreateDirectory(layouts);
        Directory.CreateDirectory(Path.Combine(layouts, "_default"));
        Directory.CreateDirectory(Path.Combine(layouts, "shortcodes"));
        File.WriteAllText(Path.Combine(layouts, "index.liquid"), "<h1>{{ site.title }}</h1>");
        File.WriteAllText(Path.Combine(layouts, "_default", "single.liquid"),
            "<article>{{ page.content }}</article>");
        File.WriteAllText(Path.Combine(layouts, "shortcodes", "note.liquid"),
            "<aside>{{ text }}</aside>");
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
    public async Task 改短代码模板后增量构建产出新形态()
    {
        var builder = CreateBuilder();
        var options = CreateOptions();

        var full = await builder.BuildAsync(options);
        Assert.True(full.Success, string.Join(" | ", full.Errors.Select(e => e.Message)));
        var pagePath = Path.Combine(_outputDir, "p1", "index.html");
        var first = File.ReadAllText(pagePath);
        Assert.Contains("<aside>v1</aside>", first, StringComparison.Ordinal);

        // 改短代码模板（内容文件不变）：增量入口收到短代码路径
        var shortcodePath = Path.Combine(_siteDir, "layouts", "shortcodes", "note.liquid");
        File.WriteAllText(shortcodePath, "<b>{{ text }}</b>");

        var incremental = await builder.IncrementalBuildAsync(options, [shortcodePath]);
        Assert.True(incremental.Success, string.Join(" | ", incremental.Errors.Select(e => e.Message)));

        var second = File.ReadAllText(pagePath);
        Assert.Contains("<b>v1</b>", second, StringComparison.Ordinal);
        Assert.DoesNotContain("<aside>", second, StringComparison.Ordinal);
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
