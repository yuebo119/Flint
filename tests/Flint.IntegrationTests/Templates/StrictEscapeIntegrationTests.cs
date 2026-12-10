// Flint 静态站点生成器
// 严格转义开关端到端（B0.4）：[security] autoEscapeTemplates 开启后
// 非 HTML 文本字段（Title/Description/Params/站点标题）实体化；
// Content 等已渲染 HTML 原样。默认关闭时一切保持原样（兼容既有主题）。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait
#pragma warning disable CA1056 // 测试中 URL 用字符串更方便

using System.Text;
using AwesomeAssertions;
using Flint.Core.Assets;
using Flint.Core.Configuration;
using Flint.Core.Content;
using Flint.Core.Models;
using Flint.Core.Site;
using Flint.Core.Templates;
using Xunit;

namespace Flint.IntegrationTests.Templates;

/// <summary>严格转义开关的双引擎集成测试</summary>
public sealed class StrictEscapeIntegrationTests : IDisposable
{
    private readonly string _siteRoot =
        Path.Combine(Path.GetTempPath(), $"flint-escape-{Guid.NewGuid():N}");
    private readonly string _outputRoot;

    public StrictEscapeIntegrationTests()
    {
        _outputRoot = Path.Combine(_siteRoot, "public");
        Directory.CreateDirectory(Path.Combine(_siteRoot, "content"));
        Directory.CreateDirectory(Path.Combine(_siteRoot, "layouts", "_default"));
        // raw 是未识别顶层键 → 进 PageContext.Params（params 段里的值会
        // 成为 Params["params"]，模板要写 page.params.params.raw，非本测意图）
        File.WriteAllText(Path.Combine(_siteRoot, "content", "post.md"), """
            +++
            title = "<script>alert(1)</script>"
            description = "<img src=x onerror=alert(2)>"
            raw = "<em>p</em>"
            +++

            <p>正文</p>
            """);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_siteRoot))
            {
                Directory.Delete(_siteRoot, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }

    private void WriteConfig(bool autoEscape) =>
        File.WriteAllText(Path.Combine(_siteRoot, "Flint.toml"), $"""
            baseURL = "https://example.com/"
            title = "<b>Site</b>"

            [security]
            autoEscapeTemplates = {(autoEscape ? "true" : "false")}
            """);

    private async Task BuildAsync(Flint.Core.Abstractions.ITemplateRenderer renderer)
    {
        var builder = new SiteBuilder(
            new ContentParser(),
            renderer,
            new AssetPipeline(),
            new ConfigLoader());
        var result = await builder.BuildAsync(new BuildOptions
        {
            SourcePath = _siteRoot,
            OutputPath = _outputRoot
        });
        result.Success.Should().BeTrue(
            "构建应成功: " + string.Join(" | ", result.Errors.Select(e => e.Message)));
    }

    private string ReadPost() =>
        File.ReadAllText(
            Path.Combine(_outputRoot, "post", "index.html"), Encoding.UTF8);

    private const string LiquidTemplate =
        "T={{ page.title }}|D={{ page.description }}|P={{ page.params.raw }}" +
        "|C={{ page.content }}|S={{ site.title }}";

    private const string ScribanTemplate =
        "T={{ page.title }}|D={{ page.description }}|P={{ page.params.raw }}" +
        "|C={{ page.content }}|S={{ site.title }}";

    [Fact]
    public async Task Liquid严格模式转义文本字段且保留内容HTML()
    {
        WriteConfig(autoEscape: true);
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "_default", "single.liquid"),
            LiquidTemplate);

        await BuildAsync(new FluidTemplateRenderer(
            Path.Combine(_siteRoot, "layouts"), "https://example.com"));

        var html = ReadPost();
        html.Should().Contain("T=&lt;script&gt;alert(1)&lt;/script&gt;", "标题应实体化");
        html.Should().Contain("D=&lt;img src=x onerror=alert(2)&gt;", "描述应实体化");
        html.Should().Contain("P=&lt;em&gt;p&lt;/em&gt;", "params 字符串应实体化");
        html.Should().Contain("C=<p>正文</p>", "已渲染内容不得二次转义");
        html.Should().Contain("S=&lt;b&gt;Site&lt;/b&gt;", "站点标题应实体化");
    }

    [Fact]
    public async Task Scriban严格模式转义文本字段且保留内容HTML()
    {
        WriteConfig(autoEscape: true);
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "_default", "single.html"),
            ScribanTemplate);

        await BuildAsync(new ScribanTemplateRenderer(Path.Combine(_siteRoot, "layouts")));

        var html = ReadPost();
        html.Should().Contain("T=&lt;script&gt;alert(1)&lt;/script&gt;", "标题应实体化");
        html.Should().Contain("D=&lt;img src=x onerror=alert(2)&gt;", "描述应实体化");
        html.Should().Contain("P=&lt;em&gt;p&lt;/em&gt;", "params 字符串应实体化");
        html.Should().Contain("C=<p>正文</p>", "已渲染内容不得二次转义");
        html.Should().Contain("S=&lt;b&gt;Site&lt;/b&gt;", "站点标题应实体化");
    }

    [Fact]
    public async Task 默认关闭时文本字段保持原样()
    {
        WriteConfig(autoEscape: false);
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "_default", "single.liquid"),
            LiquidTemplate);

        await BuildAsync(new FluidTemplateRenderer(
            Path.Combine(_siteRoot, "layouts"), "https://example.com"));

        var html = ReadPost();
        html.Should().Contain("T=<script>alert(1)</script>", "默认关不改变既有行为");
        html.Should().Contain("S=<b>Site</b>");
    }
}
