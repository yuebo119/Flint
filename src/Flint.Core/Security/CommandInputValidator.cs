// Flint 静态站点生成器
// 外部命令输入校验（D01）：deploy 子进程的远程仓库 URL 来自仓库 .git/config、
// S3 桶名来自 CLI 的 s3:// 捕获组，两者都是不可信输入。参数经
// ProcessStartInfo.ArgumentList 单参传递（不会被空白/引号分词），本校验是
// 第二道闸：拒绝会被 git 解释为选项的 '-' 前缀、含空白/控制字符的输入，
// 以及协议/字符集不在白名单内的输入。

using System.Text.RegularExpressions;

namespace Flint.Core.Security;

/// <summary>
/// 外部命令输入白名单校验
/// </summary>
public static partial class CommandInputValidator
{
    /// <summary>
    /// 远程仓库 URL 校验：拒绝以 '-' 开头（会被 git 解释为选项）、含空白/控制字符
    /// （不可能是合法 URL）、以及协议不在白名单内的输入。
    /// 本地路径（盘符/Unix 绝对/./../）与 scp 形式（git@host:path）是合法 remote，放行
    /// </summary>
    public static bool IsValidRemoteUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || url[0] == '-')
        {
            return false;
        }

        foreach (var c in url)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                return false;
            }
        }

        // 本地路径 remote（git 支持）：盘符绝对路径、Unix 绝对路径、./ 与 ../ 相对路径
        if (Path.IsPathRooted(url) || url.StartsWith("./", StringComparison.Ordinal) ||
            url.StartsWith("../", StringComparison.Ordinal))
        {
            return true;
        }

        // scp 形式 user@host:path（Uri 不识别）
        if (ScpLikeRegex().IsMatch(url))
        {
            return true;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme is "https" or "http" or "ssh" or "git" or "file"
            && (uri.Scheme == "file" || !string.IsNullOrEmpty(uri.Host));
    }

    /// <summary>
    /// S3 桶名校验：只允许 S3 命名规则字符集（字母数字、点、连字符，
    /// 首尾为字母数字，长度 3-63），空白/引号/选项无法混入
    /// </summary>
    public static bool IsValidS3Bucket(string bucket) => S3BucketRegex().IsMatch(bucket);

    /// <summary>scp 形式的 git remote：user@host:path（host 不含空白与斜杠）</summary>
    [GeneratedRegex(@"^[A-Za-z0-9._-]+@[A-Za-z0-9._-]+:.+$")]
    private static partial Regex ScpLikeRegex();

    /// <summary>S3 桶名：3-63 字符，字母数字与点、连字符，首尾为字母数字</summary>
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.-]{1,61}[A-Za-z0-9]$")]
    private static partial Regex S3BucketRegex();
}
