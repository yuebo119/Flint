// Flint 静态站点生成器
// Deploy 命令处理器

using System.Diagnostics;
using System.Text.RegularExpressions;
using Flint.Core.Security;

namespace Flint.Cli;

/// <summary>
/// Deploy 命令处理器
/// 支持多种部署目标：S3、GitHub Pages、Netlify、Vercel
/// </summary>
internal static partial class DeployHandler
{
    /// <summary>
    /// 执行部署命令
    /// </summary>
    public static async Task<int> ExecuteAsync(
        string target,
        string source,
        bool dryRun,
        bool verbose,
        bool force = false)
    {
        var sourcePath = Path.GetFullPath(source);

        if (!Directory.Exists(sourcePath))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"错误: 源目录不存在: {sourcePath}");
            Console.WriteLine("请先运行 'Flint build' 构建站点");
            Console.ResetColor();
            return 1;
        }

        // 解析部署目标
        var deployTarget = ParseTarget(target);
        if (deployTarget == null)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"错误: 无效的部署目标: {target}");
            Console.WriteLine("支持的目标格式:");
            Console.WriteLine("  s3://bucket-name          - 部署到 AWS S3");
            Console.WriteLine("  gh-pages                  - 部署到 GitHub Pages");
            Console.WriteLine("  netlify                   - 部署到 Netlify");
            Console.WriteLine("  vercel                    - 部署到 Vercel");
            Console.ResetColor();
            return 1;
        }

        if (verbose)
        {
            Console.WriteLine($"源目录: {sourcePath}");
            Console.WriteLine($"部署目标: {deployTarget.Type} - {deployTarget.Destination}");
            Console.WriteLine($"模拟运行: {dryRun}");
            Console.WriteLine();
        }

        try
        {
            return deployTarget.Type switch
            {
                DeployType.S3 => await DeployToS3Async(sourcePath, deployTarget.Destination, dryRun, verbose),
                DeployType.GitHubPages => await DeployToGitHubPagesAsync(sourcePath, dryRun, verbose, force),
                DeployType.Netlify => await DeployToNetlifyAsync(sourcePath, dryRun, verbose),
                DeployType.Vercel => await DeployToVercelAsync(sourcePath, dryRun, verbose),
                _ => throw new NotSupportedException($"不支持的部署类型: {deployTarget.Type}")
            };
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"部署失败: {ex.Message}");
            if (verbose)
            {
                Console.WriteLine(ex.StackTrace);
            }
            Console.ResetColor();
            return 1;
        }
    }

    private static DeployTarget? ParseTarget(string target)
    {
        // S3: s3://bucket-name
        var s3Match = S3Regex().Match(target);
        if (s3Match.Success)
        {
            return new DeployTarget(DeployType.S3, s3Match.Groups[1].Value);
        }

        // GitHub Pages
        if (target.Equals("gh-pages", StringComparison.OrdinalIgnoreCase) ||
            target.Equals("github-pages", StringComparison.OrdinalIgnoreCase))
        {
            return new DeployTarget(DeployType.GitHubPages, "gh-pages");
        }

        // Netlify
        if (target.Equals("netlify", StringComparison.OrdinalIgnoreCase))
        {
            return new DeployTarget(DeployType.Netlify, "netlify");
        }

        // Vercel
        if (target.Equals("vercel", StringComparison.OrdinalIgnoreCase))
        {
            return new DeployTarget(DeployType.Vercel, "vercel");
        }

        return null;
    }

    private static async Task<int> DeployToS3Async(string sourcePath, string bucket, bool dryRun, bool verbose)
    {
        Console.WriteLine($"部署到 AWS S3: {bucket}");

        // bucket 名来自 CLI 输入（s3:// 捕获组）：只允许 S3 桶名字符集。
        // 这是参数注入的第一道闸——桶名无法夹带空白/引号/选项
        if (!IsValidS3Bucket(bucket))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"错误: 非法 S3 桶名: {bucket}（只允许字母、数字、点、连字符，长度 3-63）");
            Console.ResetColor();
            return 1;
        }

        // 检查 AWS CLI 是否可用
        if (!await IsCommandAvailableAsync("aws"))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("错误: 未找到 AWS CLI，请先安装 AWS CLI");
            Console.WriteLine("安装指南: https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html");
            Console.ResetColor();
            return 1;
        }

        // --delete 让远端多余对象被删（镜像语义）：打印将要镜像的源与目标，
        // 避免"我只想上传"却意外清空 bucket 的误操作；dryRun 时同样可见
        Console.WriteLine($"镜像: {sourcePath} → s3://{bucket}（--delete：远端多余对象会被删除）");

        var args = new List<string> { "s3", "sync", sourcePath, $"s3://{bucket}", "--delete" };
        if (dryRun)
            args.Add("--dryrun");

        if (verbose)
            Console.WriteLine($"执行: aws {string.Join(' ', args)}");

        var result = await RunCommandAsync("aws", args, verbose);

        if (result == 0)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine(dryRun ? "模拟部署完成" : "部署成功！");
            Console.ResetColor();
        }

        return result;
    }

    private static async Task<int> DeployToGitHubPagesAsync(
        string sourcePath, bool dryRun, bool verbose, bool force = false)
    {
        Console.WriteLine("部署到 GitHub Pages");

        // 检查 git 是否可用
        if (!await IsCommandAvailableAsync("git"))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("错误: 未找到 git，请先安装 git");
            Console.ResetColor();
            return 1;
        }

        if (dryRun)
        {
            Console.WriteLine("模拟部署: 将执行以下操作:");
            Console.WriteLine("  1. 创建 gh-pages 分支");
            Console.WriteLine("  2. 复制构建产物");
            Console.WriteLine("  3. 提交并推送到远程仓库");
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("模拟部署完成");
            Console.ResetColor();
            return 0;
        }

        // 创建临时目录
        var tempDir = Path.Combine(Path.GetTempPath(), $"Flint-deploy-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // 获取当前仓库的远程 URL
            var remoteUrl = await GetGitRemoteUrlAsync();
            if (string.IsNullOrEmpty(remoteUrl))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("错误: 未找到 git 远程仓库");
                Console.ResetColor();
                return 1;
            }

            // remote URL 来自仓库 .git/config（不可信输入）：校验不通过直接中止。
            // 参数一律走 ArgumentList 单参传递，URL 不会被按引号/空白分词——
            // 校验是第二道闸（防 --upload-pack= 等被 git 解释为选项）
            if (!IsValidRemoteUrl(remoteUrl))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"错误: 远程仓库 URL 非法: {SanitizeRemoteUrl(remoteUrl)}");
                Console.WriteLine("只支持 https/http/ssh/git/file 协议、scp 形式或本地路径，且不得包含空白字符");
                Console.ResetColor();
                return 1;
            }

            if (verbose)
                Console.WriteLine($"远程仓库: {SanitizeRemoteUrl(remoteUrl)}");

            // 克隆 gh-pages 分支；克隆失败必须先判定分支是否真的不存在：
            // 网络/权限导致的克隆失败若走"初始化新分支 + force push"，
            // 一次抖动就会用一个新孤儿分支覆盖远端已有历史（历史 P1）。
            // 用 ls-remote 精确区分：退出码 0 = 分支存在（克隆失败即真故障，中止）；
            // 退出码 2 = 无匹配 ref（分支不存在，可安全初始化）；其余 = 探测本身失败，中止。
            var cloneResult = await RunCommandAsync("git",
                ["clone", "--branch", "gh-pages", "--single-branch", remoteUrl, tempDir], verbose);
            // 显式 --force 时为旧语义兜底：不探测远端状态，直接孤儿分支 + 强制推送。
            // 需要覆盖远端历史的流水线必须显式声明，默认路径保持"克隆失败即中止"
            var forcePush = false;
            if (cloneResult != 0)
            {
                if (force)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine("警告: --force 已启用——将用本地构建产物重建 gh-pages 并强制覆盖远端历史");
                    Console.ResetColor();
                }
                else
                {
                    var lsRemote = await RunCommandAsync(
                        "git", ["ls-remote", "--exit-code", "--heads", remoteUrl, "gh-pages"], verbose);

                    if (lsRemote == 0)
                    {
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.WriteLine("错误: gh-pages 分支存在但克隆失败（网络或权限问题），已中止以避免覆盖远端历史");
                        Console.WriteLine("请检查网络/凭据后重试；确需覆盖时加 --force（会重写远端历史）");
                        Console.ResetColor();
                        return cloneResult;
                    }

                    if (lsRemote != 2)
                    {
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.WriteLine($"错误: 无法确认远端 gh-pages 分支状态（ls-remote 退出码 {lsRemote}），已中止");
                        Console.ResetColor();
                        return lsRemote;
                    }
                }

                if (verbose)
                    Console.WriteLine("初始化新的 gh-pages 分支...");
                await RunCommandAsync("git", ["init", tempDir], verbose);
                await RunCommandAsync("git", ["-C", tempDir, "checkout", "--orphan", "gh-pages"], verbose);
                await RunCommandAsync("git", ["-C", tempDir, "remote", "add", "origin", remoteUrl], verbose);
                forcePush = force;
            }

            // 清空目录（保留 .git）
            foreach (var file in Directory.GetFiles(tempDir))
            {
                File.Delete(file);
            }
            foreach (var dir in Directory.GetDirectories(tempDir).Where(d => !d.EndsWith(".git", StringComparison.Ordinal)))
            {
                Directory.Delete(dir, true);
            }

            // 复制构建产物
            CopyDirectory(sourcePath, tempDir);

            // 添加 .nojekyll 文件
            await File.WriteAllTextAsync(Path.Combine(tempDir, ".nojekyll"), "");

            // 提交并推送（逐步检查返回值，失败时让根因可见而非只暴露最后的 push 错误）
            var addResult = await RunCommandAsync("git", ["-C", tempDir, "add", "-A"], verbose);
            if (addResult != 0)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"错误: git add 失败 (退出码 {addResult})");
                Console.ResetColor();
                return addResult;
            }

            var commitResult = await RunCommandAsync(
                "git", ["-C", tempDir, "commit", "-m", "Deploy from Flint"], verbose);
            if (commitResult != 0)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"错误: git commit 失败 (退出码 {commitResult})，常见原因: 未配置 user.name/user.email");
                Console.ResetColor();
                return commitResult;
            }

            // 普通推送即可：克隆成功后在克隆 HEAD 之上提交（快进）；分支不存在时新建孤儿
            // 分支（也是快进）。只有显式 --force 的覆盖路径才需要强制推送
            var pushArgs = new List<string> { "-C", tempDir, "push", "origin", "gh-pages" };
            if (forcePush)
            {
                pushArgs.Add("--force");
            }
            var pushResult = await RunCommandAsync("git", pushArgs, verbose);

            if (pushResult == 0)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("部署成功！");
                Console.ResetColor();
            }

            return pushResult;
        }
        finally
        {
            // 清理临时目录
            try
            { Directory.Delete(tempDir, true); }
            catch { }
        }
    }

    private static async Task<int> DeployToNetlifyAsync(string sourcePath, bool dryRun, bool verbose)
    {
        Console.WriteLine("部署到 Netlify");

        // 检查 netlify CLI 是否可用
        if (!await IsCommandAvailableAsync("netlify"))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("错误: 未找到 Netlify CLI，请先安装");
            Console.WriteLine("安装命令: npm install -g netlify-cli");
            Console.ResetColor();
            return 1;
        }

        var args = new List<string> { "deploy", $"--dir={sourcePath}" };
        if (!dryRun)
        {
            args.Add("--prod");
        }
        else
        {
            // dry-run 只打印将执行的命令：真实调用会把站点上传到 preview 环境，
            // 与 Program.cs 选项描述"模拟部署，不实际上传"相悖
            Console.WriteLine($"[dry-run] 将执行: netlify {string.Join(' ', args)}");
            return 0;
        }

        if (verbose)
            Console.WriteLine($"执行: netlify {string.Join(' ', args)}");

        var result = await RunCommandAsync("netlify", args, verbose);

        if (result == 0)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("生产部署成功！");
            Console.ResetColor();
        }

        return result;
    }

    private static async Task<int> DeployToVercelAsync(string sourcePath, bool dryRun, bool verbose)
    {
        Console.WriteLine("部署到 Vercel");

        // 检查 vercel CLI 是否可用
        if (!await IsCommandAvailableAsync("vercel"))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("错误: 未找到 Vercel CLI，请先安装");
            Console.WriteLine("安装命令: npm install -g vercel");
            Console.ResetColor();
            return 1;
        }

        // 路径作为单个参数传递（ArgumentList 不经过 shell 分词）：路径含空格/引号
        // 时不再需要手工加引号，也不可能被拆成多个选项
        var args = new List<string> { sourcePath };
        if (!dryRun)
        {
            args.Add("--prod");
        }
        else
        {
            // dry-run 只打印将执行的命令（同 netlify 分支）
            Console.WriteLine($"[dry-run] 将执行: vercel {string.Join(' ', args)}");
            return 0;
        }

        if (verbose)
            Console.WriteLine($"执行: vercel {string.Join(' ', args)}");

        var result = await RunCommandAsync("vercel", args, verbose);

        if (result == 0)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("生产部署成功！");
            Console.ResetColor();
        }

        return result;
    }

    private static async Task<bool> IsCommandAvailableAsync(string command)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = command,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("--version");

            using var process = Process.Start(psi);
            if (process == null)
                return false;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 执行子进程。参数一律经 <see cref="ProcessStartInfo.ArgumentList"/> 单参传递：
    /// 不经过 Windows 命令行按引号/空白分词，`--upload-pack=...`、含引号路径、
    /// 含空格目录名都不可能被拆成额外参数或选项（D01 参数注入的根治点）
    /// </summary>
    private static async Task<int> RunCommandAsync(string command, IReadOnlyList<string> args, bool verbose)
    {
        var psi = new ProcessStartInfo
        {
            FileName = command,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi);
        if (process == null)
            return 1;

        // 始终读取重定向的输出流：不读取会在输出超过 OS 管道缓冲（如 aws s3 sync 逐文件输出）时死锁
        var outputTask = DrainAsync(process.StandardOutput, verbose, Console.Out);
        var errorTask = DrainAsync(process.StandardError, verbose, Console.Error);

        await process.WaitForExitAsync();
        await Task.WhenAll(outputTask, errorTask);
        return process.ExitCode;
    }

    /// <summary>
    /// 消费子进程输出流；verbose 时实时转发到控制台，否则丢弃（必须消费，防止管道积满死锁）
    /// </summary>
    private static async Task DrainAsync(StreamReader reader, bool forward, TextWriter target)
    {
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            if (forward)
            {
                await target.WriteAsync(buffer, 0, read);
                await target.FlushAsync();
            }
        }
    }

    private static async Task<string?> GetGitRemoteUrlAsync()
    {
        var psi = new ProcessStartInfo
        {
            FileName = "git",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("remote");
        psi.ArgumentList.Add("get-url");
        psi.ArgumentList.Add("origin");

        using var process = Process.Start(psi);
        if (process == null)
            return null;

        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();

        return process.ExitCode == 0 ? output.Trim() : null;
    }

    /// <summary>
    /// 远程仓库 URL 校验（D01 第二道闸，实现见 <see cref="CommandInputValidator"/>）：
    /// 拒绝 '-' 前缀、空白/控制字符与非白名单协议
    /// </summary>
    internal static bool IsValidRemoteUrl(string url) => CommandInputValidator.IsValidRemoteUrl(url);

    /// <summary>
    /// S3 桶名校验（D01 第二道闸，实现见 <see cref="CommandInputValidator"/>）
    /// </summary>
    internal static bool IsValidS3Bucket(string bucket) => CommandInputValidator.IsValidS3Bucket(bucket);

    /// <summary>
    /// 脱敏远程仓库 URL 中嵌入的凭据（如 https://user:PAT@github.com/...）
    /// </summary>
    private static string SanitizeRemoteUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.UserInfo))
        {
            return url.Replace($"{uri.UserInfo}@", "***@", StringComparison.Ordinal);
        }
        return url;
    }

    private static void CopyDirectory(string sourceDir, string destDir)
    {
        foreach (var file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceDir, file);
            var destPath = Path.Combine(destDir, relativePath);
            var destDirPath = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destDirPath))
            {
                Directory.CreateDirectory(destDirPath);
            }
            File.Copy(file, destPath, true);
        }
    }

    [GeneratedRegex(@"^s3://(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex S3Regex();

    private sealed record DeployTarget(DeployType Type, string Destination);

    private enum DeployType
    {
        S3,
        GitHubPages,
        Netlify,
        Vercel
    }
}
