// Flint 静态站点生成器
// 增量全局 identity 判定测试（D02）：config/ 目录式配置与 i18n/ 翻译表是
// 全站输入，必须走全量装配且绝不作为资源拷贝进输出根。
// 修复前：两处判定都不含这两个目录，params.toml / i18n.yaml 会发布到 public/ 下。

#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait
#pragma warning disable CA2000 // 测试代码不需要处理 Dispose

using Flint.Core.Configuration;
using Flint.Core.Content;
using Flint.Core.Models;
using Flint.Core.Server;
using Flint.Core.Site;
using Flint.Core.Templates;
using Xunit;

namespace Flint.Core.Tests.Site;

/// <summary>增量路径与 dev server 的全局 identity 判定（两处索引必须同源）</summary>
public sealed class IncrementalIdentityTests
{
    private static readonly string Root =
        Path.Combine(Path.GetTempPath(), "flint-identity-tests");

    [Theory]
    [InlineData("config/_default/params.toml")]
    [InlineData("config/_default/hugo.toml")]
    [InlineData("config/production/params.yaml")]
    [InlineData("i18n/zh-cn.yaml")]
    [InlineData("i18n/en.toml")]
    [InlineData("data/authors.json")]
    [InlineData("archetypes/default.md")]
    [InlineData("Config/_default/params.toml")]
    [InlineData("I18N/en.yaml")]
    public void 站点根全局输入目录两处判定都命中(string relative)
    {
        var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

        Assert.True(SiteBuilder.IsGlobalIdentityPath(path, Root), $"IsGlobalIdentityPath: {relative}");
        Assert.True(DevServer.IsGlobalChange(path, Root), $"IsGlobalChange: {relative}");
    }

    [Theory]
    [InlineData("themes/my-theme/i18n/en.yaml")]
    [InlineData("themes/my-theme/config/_default/params.toml")]
    [InlineData("themes/my-theme/shortcodes/note.html")]
    [InlineData("themes/my-theme/data/authors.json")]
    public void 主题内全局输入目录走增量回退全量(string relative)
    {
        var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

        // dev server 侧不直接判全量（主题 layouts 走依赖图增量是设计意图），
        // 但增量函数收到该路径必须强制全量装配
        Assert.True(SiteBuilder.IsGlobalIdentityPath(path, Root), $"IsGlobalIdentityPath: {relative}");
    }

    [Theory]
    [InlineData("content/posts/a.md")]
    [InlineData("assets/css/main.css")]
    [InlineData("static/img/logo.png")]
    [InlineData("layouts/_default/single.html")]
    [InlineData("themes/my-theme/layouts/_default/single.html")]
    [InlineData("themes/my-theme/assets/js/app.js")]
    public void 资源与内容文件不应判定为全局identity(string relative)
    {
        var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

        Assert.False(SiteBuilder.IsGlobalIdentityPath(path, Root), $"IsGlobalIdentityPath: {relative}");
        Assert.False(DevServer.IsGlobalChange(path, Root), $"IsGlobalChange: {relative}");
    }

    [Fact]
    public void 顶层配置文件两种判定都命中()
    {
        foreach (var name in new[] { "flint.toml", "config.yaml", "hugo.json" })
        {
            var path = Path.Combine(Root, name);
            Assert.True(SiteBuilder.IsGlobalIdentityPath(path, Root), name);
            Assert.True(DevServer.IsGlobalChange(path, Root), name);
        }
    }
}

/// <summary>
/// 端到端锁定（D02）：目录式配置变化后，①配置值必须生效；②配置文件绝不进输出根。
/// 修复前 params.toml 被当资源原样写进 public/config/_default/，且配置变更不生效。
/// </summary>
public sealed class IncrementalConfigIdentityE2ETests : IDisposable
{
    private readonly string _siteDir;
    private readonly string _outputDir;

    public IncrementalConfigIdentityE2ETests()
    {
        _siteDir = Path.Combine(Path.GetTempPath(), $"Flint-config-identity-{Guid.NewGuid():N}");
        _outputDir = Path.Combine(_siteDir, "public");
        Directory.CreateDirectory(_siteDir);

        var configDir = Path.Combine(_siteDir, "config", "_default");
        Directory.CreateDirectory(configDir);
        File.WriteAllText(Path.Combine(configDir, "hugo.toml"),
            "baseURL = \"https://example.com/\"\ntitle = \"配置站\"\n");
        File.WriteAllText(Path.Combine(configDir, "params.toml"),
            "subtitle = \"v1\"\n");

        Directory.CreateDirectory(Path.Combine(_siteDir, "content", "posts"));
        File.WriteAllText(Path.Combine(_siteDir, "content", "posts", "p1.md"), """
            +++
            title = "文章一"
            date = 2026-01-01T00:00:00Z
            draft = false
            +++

            正文一。
            """);

        var layouts = Path.Combine(_siteDir, "layouts");
        Directory.CreateDirectory(layouts);
        Directory.CreateDirectory(Path.Combine(layouts, "_default"));
        File.WriteAllText(Path.Combine(layouts, "index.liquid"),
            "<h1>{{ site.title }}</h1><p>{{ site.params.subtitle }}</p>");
        File.WriteAllText(Path.Combine(layouts, "_default", "single.liquid"),
            "<article>{{ page.title }}</article>");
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

    [Fact]
    public async Task 目录式配置变更走全量且配置文件不入输出根()
    {
        var builder = new SiteBuilder(
            new ContentParser(),
            new FluidTemplateRenderer(Path.Combine(_siteDir, "layouts"), "https://example.com"),
            new StubAssetPipeline(_siteDir, _outputDir),
            new ConfigLoader());
        var options = new BuildOptions
        {
            SourcePath = _siteDir,
            OutputPath = _outputDir,
            Parallelism = 1
        };

        var full = await builder.BuildAsync(options);
        Assert.True(full.Success, string.Join(" | ", full.Errors.Select(e => e.Message)));
        Assert.Contains("v1", File.ReadAllText(Path.Combine(_outputDir, "index.html")));
        Assert.False(Directory.Exists(Path.Combine(_outputDir, "config")),
            "config/ 目录不得出现在输出根");

        // 模拟 watcher：改 params.toml 后走增量入口（内部应转全量）
        var paramsPath = Path.Combine(_siteDir, "config", "_default", "params.toml");
        File.WriteAllText(paramsPath, "subtitle = \"v2\"\n");
        var incremental = await builder.IncrementalBuildAsync(options, [paramsPath]);

        Assert.True(incremental.Success, string.Join(" | ", incremental.Errors.Select(e => e.Message)));
        Assert.Contains("v2", File.ReadAllText(Path.Combine(_outputDir, "index.html")));
        Assert.False(File.Exists(Path.Combine(_outputDir, "config", "_default", "params.toml")),
            "params.toml 不得被当作资产发布到 public/config/");
    }

    /// <summary>
    /// 模拟 CLI 真实 AssetPipeline 的路径语义（BuildHandler：SourceDirectory=站点根、
    /// OutputDirectory=输出根）——源相对路径原样映射到输出根。修复前 config 变更
    /// 落入资产集合时，params.toml 会被发布到 public/config/_default/。
    /// </summary>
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
