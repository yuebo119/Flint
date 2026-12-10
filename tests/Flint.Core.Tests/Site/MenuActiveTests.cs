// Flint 静态站点生成器
// 菜单 active 投影（B1.12）：规则矩阵（相等/后代/目录边界/根/外链）与
// 按当前渲染页动态重算——站点对象在单次构建内全部页面共享，is_active
// 不能在构造时固定，只能在成员读取时按"此刻渲染哪一页"投影。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait

using Flint.Core.Configuration;
using Flint.Core.Site;
using Xunit;

namespace Flint.Core.Tests.Site;

/// <summary>菜单 IsActive 规则与动态投影</summary>
public sealed class MenuActiveTests
{
    [Theory]
    [InlineData("/", "/", true)]
    [InlineData("/", "/posts/", false)]
    [InlineData("/posts/", "/posts/", true)]
    [InlineData("/posts/", "/posts/hello/", true)]
    [InlineData("/posts", "/posts/hello/", true)]
    [InlineData("/posts", "/posts-other/", false)]
    [InlineData("/posts/", "/posts-other/", false)]
    [InlineData("/about/", "/about-us/", false)]
    [InlineData("/Posts/", "/posts/hello/", true)]
    [InlineData("https://example.com/x", "/x/", false)]
    [InlineData("posts/", "/posts/", false)]
    [InlineData("", "/posts/", false)]
    public void active规则(string link, string current, bool expected)
    {
        Assert.Equal(expected, MenuBuilder.ComputeIsActive(link, current));
    }

    [Fact]
    public void 无当前页时不active()
    {
        Assert.False(MenuBuilder.ComputeIsActive("/posts/", null));
        Assert.False(MenuBuilder.ComputeIsActive(null, "/posts/"));
    }

    [Fact]
    public void 构建后按当前页动态投影()
    {
        var builder = new MenuBuilder();
        builder.AddMenuItem("main", new MenuItemConfig { Name = "Home", URL = "/" });
        builder.AddMenuItem("main", new MenuItemConfig { Name = "Posts", URL = "/posts/" });
        builder.AddMenuItem("main", new MenuItemConfig { Name = "About", URL = "/about/" });
        var menus = builder.Build();

        BuildRenderStateAccess.SetCurrentPageRelPermalink("/");
        Assert.Equal([true, false, false], menus["main"].Select(i => i.IsActive).ToArray());

        // 文章页：Posts active（后代页）
        BuildRenderStateAccess.SetCurrentPageRelPermalink("/posts/hello/");
        Assert.Equal([false, true, false], menus["main"].Select(i => i.IsActive).ToArray());

        // 换页必须重算，不能读到上一页的缓存
        BuildRenderStateAccess.SetCurrentPageRelPermalink("/about/");
        Assert.Equal([false, false, true], menus["main"].Select(i => i.IsActive).ToArray());
    }

    [Fact]
    public void 子菜单递归投影()
    {
        var builder = new MenuBuilder();
        builder.AddMenuItem("main", new MenuItemConfig
        {
            Name = "Docs",
            URL = "/docs/",
            Identifier = "docs"
        });
        builder.AddMenuItem("main", new MenuItemConfig
        {
            Name = "Intro",
            URL = "/docs/intro/",
            Parent = "docs",
            Identifier = "intro"
        });
        var menus = builder.Build();

        BuildRenderStateAccess.SetCurrentPageRelPermalink("/docs/intro/");
        var docs = Assert.Single(menus["main"]);
        Assert.True(docs.IsActive);
        var intro = Assert.Single(docs.Children);
        Assert.True(intro.IsActive);

        BuildRenderStateAccess.SetCurrentPageRelPermalink("/other/");
        var docsAgain = menus["main"][0];
        Assert.False(docsAgain.IsActive);
        Assert.False(docsAgain.Children[0].IsActive);
    }

    [Fact]
    public void 显式currentPath固定投影()
    {
        var builder = new MenuBuilder();
        builder.AddMenuItem("main", new MenuItemConfig { Name = "Posts", URL = "/posts/" });
        var menus = builder.Build("/posts/hello/");

        // 渲染期当前页不同，但显式传参的构建结果固定该页
        BuildRenderStateAccess.SetCurrentPageRelPermalink("/about/");
        Assert.True(menus["main"][0].IsActive);
    }
}
