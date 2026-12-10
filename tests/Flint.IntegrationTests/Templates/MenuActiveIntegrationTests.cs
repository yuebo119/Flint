// Flint 静态站点生成器
// 菜单导航高亮端到端（B1.12）：双引擎按当前渲染页投影 is_active。
// 站点对象在单次构建内全部页面共享，active 只能在成员读取时逐页计算；
// 本测试锁定 Fluid 与 Scriban 两条路径的高亮行为一致。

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

/// <summary>菜单 active 高亮的双引擎集成测试</summary>
public sealed class MenuActiveIntegrationTests : IDisposable
{
    private readonly string _siteRoot =
        Path.Combine(Path.GetTempPath(), $"flint-menu-{Guid.NewGuid():N}");
    private readonly string _outputRoot;

    public MenuActiveIntegrationTests()
    {
        _outputRoot = Path.Combine(_siteRoot, "public");
        Directory.CreateDirectory(Path.Combine(_siteRoot, "content", "posts"));
        Directory.CreateDirectory(Path.Combine(_siteRoot, "layouts", "_default"));
        File.WriteAllText(Path.Combine(_siteRoot, "Flint.toml"), """
            baseURL = "https://example.com/"
            title = "menu-active"

            [menus]
              [[menus.main]]
                name = "Home"
                url = "/"
                weight = 1
              [[menus.main]]
                name = "Posts"
                url = "/posts/"
                weight = 2
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "content", "_index.md"),
            "---\ntitle: Home\n---\n");
        File.WriteAllText(Path.Combine(_siteRoot, "content", "posts", "_index.md"),
            "---\ntitle: Posts\n---\n");
        File.WriteAllText(Path.Combine(_siteRoot, "content", "posts", "hello.md"),
            "---\ntitle: Hello\n---\nBody\n");
        File.WriteAllText(Path.Combine(_siteRoot, "content", "about.md"),
            "---\ntitle: About\n---\nBody\n");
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

    private string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(_outputRoot, relativePath), Encoding.UTF8);

    [Fact]
    public async Task Liquid站点菜单按当前页高亮()
    {
        const string body =
            "{% for item in site.menus.main %}{{ item.Name }}={{ item.IsActive }};{% endfor %}";
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "index.liquid"), "HOME|" + body);
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "_default", "list.liquid"), "LIST|" + body);
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "_default", "single.liquid"), "SINGLE|" + body);

        await BuildAsync(new FluidTemplateRenderer(
            Path.Combine(_siteRoot, "layouts"), "https://example.com"));

        var home = Read("index.html");
        home.Should().Contain("Home=true", "首页应高亮 Home");
        home.Should().Contain("Posts=false");

        var section = Read(Path.Combine("posts", "index.html"));
        section.Should().Contain("Posts=true", "section 页应高亮 Posts");
        section.Should().Contain("Home=false");

        var post = Read(Path.Combine("posts", "hello", "index.html"));
        post.Should().Contain("Posts=true", "后代页应高亮父级菜单项");
        post.Should().Contain("Home=false");

        var about = Read(Path.Combine("about", "index.html"));
        about.Should().Contain("Home=false");
        about.Should().Contain("Posts=false");
    }

    [Fact]
    public async Task Scriban页面来源菜单的Hugo函数语义()
    {
        // front matter 菜单（Hugo 的 MenuEntry.Page 非 nil 场景）
        File.WriteAllText(Path.Combine(_siteRoot, "content", "posts", "hello.md"), """
            ---
            title: Hello
            menu:
              main:
                name: Hello
            ---
            Body
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "_default", "single.html"),
            "{{ for item in site.menus.main }}{{ item.name }}:{{ item.has_page }}:" +
            "{{ has_menu_current \"main\" item }}:{{ is_menu_current \"main\" item }};{{ end }}");

        await BuildAsync(new ScribanTemplateRenderer(Path.Combine(_siteRoot, "layouts")));

        var post = Read(Path.Combine("posts", "hello", "index.html"));
        // 页面来源项：is_menu_current 同页为真；has_menu_current 对非 section 自身为假
        post.Should().Contain("Hello:true:false:true;");
        // config 菜单项无页面对象：两个函数恒假（Hugo 语义，techdoc/loveit/stack 基准）
        post.Should().Contain("Home:false:false:false;");
        post.Should().Contain("Posts:false:false:false;");
    }

    [Fact]
    public async Task Scriban站点菜单按当前页高亮()
    {
        const string body =
            "{{ for item in site.menus.main }}{{ item.name }}={{ item.is_active }};{{ end }}";
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "index.html"), "HOME|" + body);
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "_default", "list.html"), "LIST|" + body);
        File.WriteAllText(Path.Combine(_siteRoot, "layouts", "_default", "single.html"), "SINGLE|" + body);

        await BuildAsync(new ScribanTemplateRenderer(Path.Combine(_siteRoot, "layouts")));

        var home = Read("index.html");
        home.Should().Contain("Home=true", "首页应高亮 Home");
        home.Should().Contain("Posts=false");

        var section = Read(Path.Combine("posts", "index.html"));
        section.Should().Contain("Posts=true", "section 页应高亮 Posts");
        section.Should().Contain("Home=false");

        var post = Read(Path.Combine("posts", "hello", "index.html"));
        post.Should().Contain("Posts=true", "后代页应高亮父级菜单项");
        post.Should().Contain("Home=false");

        var about = Read(Path.Combine("about", "index.html"));
        about.Should().Contain("Home=false");
        about.Should().Contain("Posts=false");
    }
}
