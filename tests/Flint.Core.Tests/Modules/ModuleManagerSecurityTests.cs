// Flint 静态站点生成器
// 模块安全测试（B0.5）：lockfile 是入库存档，写入前必须剥离 URL 中的凭据
//（https://user:token@host/...）；scp 形式（git@host:repo）的用户名是协议一部分，保留。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait

using Flint.Core.Modules;
using Xunit;

namespace Flint.Core.Tests.Modules;

/// <summary>lockfile 脱敏与模块输入校验</summary>
public sealed class ModuleManagerSecurityTests
{
    [Theory]
    [InlineData("https://user:token@github.com/a/b.git")]
    [InlineData("https://oauth2:ghp_abcdef@gitlab.com/x/y.git")]
    [InlineData("http://user:pass@example.com/repo.git")]
    public void URL凭据被剥离(string candidate)
    {
        var stripped = ModuleManager.StripCredentialsFromUrl(candidate);

        Assert.DoesNotContain("token", stripped, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ghp_", stripped, StringComparison.Ordinal);
        Assert.DoesNotContain(":pass@", stripped, StringComparison.Ordinal);
        Assert.DoesNotContain("@", stripped, StringComparison.Ordinal);
        Assert.StartsWith(candidate.StartsWith("https", StringComparison.OrdinalIgnoreCase) ? "https://" : "http://",
            stripped, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("https://github.com/a/b.git")]
    [InlineData("git@github.com:a/b.git")]           // scp 形式：用户名是协议一部分，保留
    [InlineData("ssh://git@github.com/a/b.git")]      // ssh 用户名非凭据
    [InlineData("owner/repo")]
    [InlineData("/local/path/repo")]
    [InlineData("C:/local/repo")]
    public void 无凭据URL原样保留(string candidate)
    {
        Assert.Equal(candidate, ModuleManager.StripCredentialsFromUrl(candidate));
    }
}
