// Flint 静态站点生成器
// PageContext 克隆完整性（B1.1 / D04）：WithPaginator/WithDates 走 Clone，
// 克隆必须携带全部字段。修复前 ExplicitSummary 与 Translations 漏拷，
// 分页第 2 页起 .IsTranslated 恒 false、语言切换链接消失、.Params.summary 回落为空。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait

using Flint.Core.Abstractions;
using Xunit;

namespace Flint.Core.Tests.Abstractions;

/// <summary>PageContext.Clone 的字段清单锁定</summary>
public sealed class PageContextCloneTests
{
    private static PageContext CreatePage()
    {
        var page = new PageContext
        {
            Title = "文章",
            Content = "<p>正文</p>",
            Permalink = "https://example.com/zh-cn/posts/a/",
            RelPermalink = "/zh-cn/posts/a/",
            Date = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Tags = [],
            Categories = [],
            WordCount = 2,
            ReadingTime = TimeSpan.FromMinutes(1),
            ExplicitSummary = "显式摘要",
            Summary = "摘要",
            Language = "zh-cn",
            Kind = "page"
        };
        page.Translations = [new TranslationLink
        {
            Language = "en",
            LanguageName = "English",
            Permalink = "https://example.com/posts/a/"
        }];
        return page;
    }

    [Fact]
    public void 分页克隆保留显式摘要与翻译链()
    {
        var page = CreatePage();
        var pager = PaginatorView.Create(
            [page], 2, 1, page.RelPermalink, "page");

        var cloned = page.WithPaginator(pager, "https://example.com");

        Assert.Equal("显式摘要", cloned.ExplicitSummary);
        Assert.True(cloned.IsTranslated);
        Assert.Single(cloned.Translations);
        Assert.Equal("en", cloned.Translations[0].Language);
        Assert.Equal(page.Params.Count, cloned.Params.Count);
    }

    [Fact]
    public void 日期克隆保留显式摘要与翻译链()
    {
        var page = CreatePage();

        var cloned = page.WithDates(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), null);

        Assert.Equal("显式摘要", cloned.ExplicitSummary);
        Assert.True(cloned.IsTranslated);
    }
}
