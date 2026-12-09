// Flint 静态站点生成器
// 多语言 bundle 识别（B1.7 / D11）：index.zh-cn.md 与 _index.zh-cn.md 必须剥语言
// 后缀后识别为 leaf/branch bundle；语言版 section 页的 .Section 不得是语言码。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait

using Flint.Core.Site.PageTrees;
using Xunit;

namespace Flint.Core.Tests.Site;

/// <summary>多语言 bundle key 与 section 推导</summary>
public sealed class MultilanguageBundleTests
{
    [Theory]
    [InlineData("posts/_index.zh-cn.md", "/posts", PageBundleType.Branch)]
    [InlineData("posts/index.zh-cn.md", "/posts", PageBundleType.LeafBundle)]
    [InlineData("_index.zh-cn.md", "", PageBundleType.Branch)]
    [InlineData("posts/_index.md", "/posts", PageBundleType.Branch)]
    public void 语言后缀的index文件仍识别为bundle(string relative, string expectedKey, PageBundleType expectedType)
    {
        var (key, type) = PageTree.KeyForContentFile(relative);
        Assert.Equal(expectedKey, key, StringComparer.Ordinal);
        Assert.Equal(expectedType, type);
    }

    [Fact]
    public void 普通带点文件名不被当index()
    {
        // 只剥 index/_index 的语言后缀，普通文件名的点保持原样
        var (key, type) = PageTree.KeyForContentFile("posts/v1.2-notes.md");
        Assert.Equal("/posts/v1.2-notes", key, StringComparer.Ordinal);
        Assert.Equal(PageBundleType.Single, type);
    }
}
