// Flint 静态站点生成器
// Deploy 参数注入防护测试（D01）：remote URL 来自仓库 .git/config（不可信输入），
// S3 桶名来自 CLI 捕获组。修复前子进程参数用字符串插值拼进 ProcessStartInfo.Arguments，
// 按引号/空白分词——恶意 origin 含 --upload-pack=<cmd> 时构成参数注入。
// 修复后参数一律经 ArgumentList 单参传递，且两个入口都做白名单校验。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait

using Flint.Core.Security;
using Xunit;

namespace Flint.Core.Tests.Security;

/// <summary>远程仓库 URL 与 S3 桶名校验</summary>
public sealed class CommandInputValidatorTests
{
    [Theory]
    [InlineData("--upload-pack=calc https://github.com/a/b.git")]
    [InlineData("--upload-pack=calc")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("https://github.com/a b.git")]
    [InlineData("git@github.com:a b.git")]
    [InlineData("-https://github.com/a/b.git")]
    [InlineData("ext::sh -c calc")]
    public void 恶意或非法远程URL被拒绝(string candidate)
    {
        Assert.False(CommandInputValidator.IsValidRemoteUrl(candidate));
    }

    [Theory]
    [InlineData("https://github.com/a/b.git")]
    [InlineData("http://localhost:3000/repo.git")]
    [InlineData("git@github.com:a/b.git")]
    [InlineData("ssh://git@github.com/a/b.git")]
    [InlineData("file:///c:/repos/x")]
    [InlineData("C:/repos/x")]
    [InlineData("./local/repo")]
    [InlineData("../sibling/repo")]
    public void 合法远程URL被接受(string candidate)
    {
        Assert.True(CommandInputValidator.IsValidRemoteUrl(candidate));
    }

    [Theory]
    [InlineData("my-bucket")]
    [InlineData("my.bucket-2")]
    [InlineData("abc")]
    public void 合法S3桶名被接受(string bucket)
    {
        Assert.True(CommandInputValidator.IsValidS3Bucket(bucket));
    }

    [Theory]
    [InlineData("x --delete")]
    [InlineData("\"x\"")]
    [InlineData("-x")]
    [InlineData("a")]
    [InlineData("bucket/prefix")]
    [InlineData("b\u0000x")]
    public void 非法S3桶名被拒绝(string bucket)
    {
        Assert.False(CommandInputValidator.IsValidS3Bucket(bucket));
    }
}
