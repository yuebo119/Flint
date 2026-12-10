// Flint 静态站点生成器
// 严格模板转义工具（B0.4）：开关语义、五字符实体化、参数树递归与作用域重置。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait

using Flint.Core.Site;
using Flint.Core.Templates;
using Xunit;

namespace Flint.Core.Tests.Templates;

/// <summary>StrictTemplateEscaper 规则</summary>
public sealed class StrictTemplateEscaperTests : IDisposable
{
    public void Dispose() => BuildRenderStateAccess.SetAutoEscapeTemplates(false);

    [Fact]
    public void 开关关闭时原样返回()
    {
        BuildRenderStateAccess.SetAutoEscapeTemplates(false);

        Assert.Equal("<b>x</b>", StrictTemplateEscaper.Text("<b>x</b>"));
        var dict = new Dictionary<string, object> { ["k"] = "<i>" };
        Assert.Same(dict, StrictTemplateEscaper.Value(dict));
    }

    [Fact]
    public void 开关开启时文本转义五字符()
    {
        BuildRenderStateAccess.SetAutoEscapeTemplates(true);

        Assert.Equal(
            "&lt;a href=&quot;x&quot;&gt;&amp;&#39;",
            StrictTemplateEscaper.Text("<a href=\"x\">&'"));
        Assert.Null(StrictTemplateEscaper.Text(null));
    }

    [Fact]
    public void 参数树递归转义且非字符串原样()
    {
        BuildRenderStateAccess.SetAutoEscapeTemplates(true);
        var source = new Dictionary<string, object>
        {
            ["s"] = "<b>",
            ["n"] = 3,
            ["flag"] = true,
            ["nested"] = new Dictionary<string, object> { ["x"] = "<i>" },
            ["list"] = new List<object> { "<u>", 1 }
        };

        var result = Assert.IsType<Dictionary<string, object>>(StrictTemplateEscaper.Value(source));
        Assert.Equal("&lt;b&gt;", result["s"]);
        Assert.Equal(3, result["n"]);
        Assert.Equal(true, result["flag"]);
        var nested = Assert.IsType<Dictionary<string, object>>(result["nested"]);
        Assert.Equal("&lt;i&gt;", nested["x"]);
        var list = Assert.IsType<List<object>>(result["list"]);
        Assert.Equal("&lt;u&gt;", list[0]);
        Assert.Equal(1, list[1]);
    }

    [Fact]
    public void BeginBuildScope重置开关()
    {
        BuildRenderStateAccess.SetAutoEscapeTemplates(true);
        Assert.True(StrictTemplateEscaper.Enabled);

        BuildRenderStateAccess.BeginBuildScope();
        Assert.False(StrictTemplateEscaper.Enabled);
    }
}
