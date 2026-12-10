// Flint 静态站点生成器
// 目录式配置深合并（B1.9 / D13）：嵌套映射此前是 Dictionary<object, object?>，
// 深合并的类型检查不命中 → 目录式配置的嵌套段退化为整段替换（丢键）。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait

using Flint.Core.Configuration;
using Xunit;

namespace Flint.Core.Tests.Configuration;

/// <summary>配置深合并与布尔词表</summary>
public sealed class ConfigDeepMergeTests : IDisposable
{
    private readonly string _siteDir;

    public ConfigDeepMergeTests()
    {
        _siteDir = Path.Combine(Path.GetTempPath(), $"Flint_deepmerge_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_siteDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_siteDir))
            {
                Directory.Delete(_siteDir, true);
            }
        }
        catch
        {
            // 忽略清理错误
        }
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task 目录式配置嵌套段逐键深合并()
    {
        // D13：嵌套映射此前是 Dictionary<object, object?>，深合并类型检查不命中
        // → 同段的后续文件整段替换前文件（丢键）。
        // 目录式配置下顶层 Flint.toml 不参与（Hugo 语义），场景取两个段文件：
        // 排序 params.toml 先、params.yaml 后，后者合并时须保留前者已建立的键
        var configDir = Path.Combine(_siteDir, "config", "_default");
        Directory.CreateDirectory(configDir);
        File.WriteAllText(Path.Combine(configDir, "hugo.toml"), """
            baseURL = "https://example.com/"
            title = "T"
            """);
        File.WriteAllText(Path.Combine(configDir, "params.toml"), """
            [site]
            author = "B"
            """);
        File.WriteAllText(Path.Combine(configDir, "params.yaml"), """
            site:
              url: https://a/
            """);

        var config = await new ConfigLoader().AutoLoadAsync(_siteDir);

        var site = config.Params["site"] as Dictionary<string, object>;
        Assert.NotNull(site);
        Assert.Equal("B", site["author"]?.ToString(), StringComparer.Ordinal);      // 前段键保留（深合并）
        Assert.Equal("https://a/", site["url"]?.ToString(), StringComparer.Ordinal); // 后段键写入
    }

    [Theory]
    [InlineData("yes", true)]
    [InlineData("on", true)]
    [InlineData("no", false)]
    [InlineData("off", false)]
    public void 布尔词表兼容YAML11写法(string raw, bool expected)
    {
        // D14：GetDictBool 原实现只认 true/false，buildDrafts: yes 静默为 false
        var toml = "baseURL = \"https://x/\"\ntitle = \"T\"\nbuildDrafts = \"" + raw + "\"\n";
        var config = ConfigParser.ParseToml(toml);
        Assert.Equal(expected, config.BuildDrafts);
    }
}
