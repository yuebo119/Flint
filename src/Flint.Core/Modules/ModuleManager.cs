// Flint 静态站点生成器
// 模块管理器实现（AOT 兼容）

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flint.Core.Abstractions;
using Flint.Core.Configuration;

namespace Flint.Core.Modules;

/// <summary>
/// 模块管理器 - 管理主题和模块的安装、更新和依赖解析
/// 供应链安全：版本锁定于 Flint.lock（含 SHA256），下载有超时与大小上限，失败显式报错不静默降级
/// </summary>
public sealed partial class ModuleManager : IDisposable
{
    private const int DownloadTimeoutSeconds = 30;

    /// <summary>
    /// 下载包大小上限（100MB），防止超大响应耗尽内存
    /// </summary>
    private const long MaxDownloadBytes = 100L * 1024 * 1024;

    private readonly string _modulesPath;
    private readonly string _lockFilePath;
    private readonly HttpClient _httpClient;
    private bool _disposed;

    public ModuleManager(string sitePath)
    {
        _modulesPath = Path.Combine(sitePath, "themes");
        _lockFilePath = Path.Combine(sitePath, "Flint.lock");
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(DownloadTimeoutSeconds)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Flint/1.0");
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async ValueTask<ModuleDescriptor> GetAsync(string repository, string? version = null, CancellationToken cancellationToken = default)
    {
        // 安装源分发（对齐 Hugo 生态现实：主题存量以 git repo 形态托管）：
        // ① git URL / *.git → git clone；② 本地目录 → 复制安装；③ owner/repo → GitHub Releases。
        // .git 后缀判定先于目录判定："<repo>/.git" 是真实目录但语义是 git 仓库
        if (repository.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ||
            repository.Contains("://"))
        {
            return await InstallFromGitAsync(repository, version, cancellationToken);
        }

        if (Directory.Exists(repository))
        {
            return await InstallFromLocalAsync(repository, cancellationToken);
        }

        // owner/repo 形态：@ref 后缀（tag/branch）走 git；纯 tag/版本走 Releases
        string? gitRef = null;
        var atSign = repository.IndexOf('@');
        if (atSign > 0)
        {
            gitRef = repository[(atSign + 1)..];
            repository = repository[..atSign];
            // ParseRepository 返回元组：直接插值会得到 "(owner, repo)" 这种 URL
            // （2026-10-22 由新增的参数校验暴露：`mod get owner/repo@main` 实际
            // 一直拼出畸形地址，git clone 必然失败）
            var (gitOwner, gitRepo) = ParseRepository(repository);
            return await InstallFromGitAsync(BuildGitUrl(gitOwner, gitRepo), gitRef, cancellationToken);
        }

        var (owner, repo) = ParseRepository(repository);

        // lockfile 中已固定版本的模块优先于 latest（保证可复现安装）
        version ??= await GetLockVersionAsync(repo, cancellationToken)
                    ?? await GetLatestVersionAsync(owner, repo, cancellationToken);

        var modulePath = Path.Combine(_modulesPath, repo);
        var sha256 = await DownloadModuleAsync(owner, repo, version, modulePath, repo, cancellationToken);
        var descriptor = await ReadModuleDescriptorAsync(modulePath, cancellationToken);
        await UpdateLockFileAsync(repo, descriptor, version, sha256, $"{owner}/{repo}", cancellationToken);

        // 成功回执里的版本必须是**实际安装版本**（lockfile 记录值），不是 theme.toml
        // 自述版本：第三方主题的 theme.toml 普遍只有 [version].min，读出来是默认
        // "1.0.0"，而实际装的是 v4.2.6 这类 tag
        return new ModuleDescriptor
        {
            Name = descriptor.Name,
            Version = version,
            Repository = descriptor.Repository,
            Description = descriptor.Description,
            License = descriptor.License,
            MinVersion = descriptor.MinVersion,
            Tags = descriptor.Tags,
            LocalPath = modulePath
        };
    }

    /// <summary>
    /// 本地路径安装：目录必须含 theme.toml，复制到 themes/&lt;name&gt;（已有则报错，
    /// 更新走 update 语义）；lockfile 记录 source=local
    /// </summary>
    private async ValueTask<ModuleDescriptor> InstallFromLocalAsync(string sourcePath, CancellationToken ct)
    {
        var themeToml = Path.Combine(sourcePath, "theme.toml");
        if (!File.Exists(themeToml))
        {
            throw new InvalidOperationException($"本地主题缺少 theme.toml: {sourcePath}");
        }

        var descriptor = await ReadModuleDescriptorAsync(sourcePath, ct);
        // 目录名取来源（本地目录名），不取自述名：详见 DeriveInstallName
        var installName = DeriveInstallName(sourcePath);
        ValidateModuleName(installName);
        var modulePath = Path.Combine(_modulesPath, installName);
        if (Directory.Exists(modulePath))
        {
            throw new InvalidOperationException($"模块已存在: {installName}（先 remove 再安装）");
        }

        Directory.CreateDirectory(_modulesPath);
        CopyDirectory(sourcePath, modulePath);
        var verified = await ReadModuleDescriptorAsync(modulePath, ct);
        await UpdateLockFileAsync(installName, verified, "local", "local", "local", ct);
        return verified;
    }

    /// <summary>
    /// git 安装：clone --depth 1 到临时目录，取 HEAD 短 SHA 写 lockfile；
    /// ref 为空时用默认分支。git 不可用/仓库无 theme.toml 时显式报错
    /// </summary>
    private async ValueTask<ModuleDescriptor> InstallFromGitAsync(string gitUrl, string? refName, CancellationToken ct)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"flint-mod-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            ValidateGitValue("git 仓库地址", gitUrl);
            if (refName is not null)
            {
                ValidateGitValue("git ref", refName);
            }

            var cloneArgs = new List<string> { "clone", "--depth", "1", "--quiet" };
            if (refName is not null)
            {
                cloneArgs.Add("--branch");
                cloneArgs.Add(refName);
            }

            cloneArgs.Add(gitUrl);
            cloneArgs.Add(tempDir);
            var (code, output, error) = await RunGitAsync(cloneArgs, ct);
            if (code != 0)
            {
                throw new InvalidOperationException($"git clone 失败（{gitUrl}@{refName ?? "默认分支"}）: {error}{output}");
            }

            var descriptor = await ReadModuleDescriptorAsync(tempDir, ct);
            // 目录名取仓库名（与 zip 安装形态一致），不取自述名：详见 DeriveInstallName
            var installName = DeriveInstallName(gitUrl);
            ValidateModuleName(installName);
            var modulePath = Path.Combine(_modulesPath, installName);
            if (Directory.Exists(modulePath))
            {
                throw new InvalidOperationException($"模块已存在: {installName}（先 remove 再安装）");
            }

            Directory.CreateDirectory(_modulesPath);
            CopyDirectory(tempDir, modulePath);
            // HEAD 短 SHA 是 lockfile 的最佳努力信息：部分环境（杀软实时扫描锁新写
            // pack 文件）会令紧随 clone 的读取被拒，此时不阻断安装，sha 记 "unknown"
            var headSha = "unknown";
            try
            {
                var (_, shaOut, _) = await RunGitAsync(["-C", tempDir, "rev-parse", "HEAD"], ct);
                var trimmed = shaOut.Trim();
                if (trimmed.Length > 0)
                {
                    headSha = trimmed[..Math.Min(12, trimmed.Length)];
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
            var verified = await ReadModuleDescriptorAsync(modulePath, ct);
            await UpdateLockFileAsync(installName, verified, refName ?? headSha, headSha, gitUrl, ct);
            return verified;
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    /// <summary>
    /// 由 owner/repo 组装 git 克隆地址。<c>ParseRepository</c> 返回元组，
    /// 直接对数插值会拼出 "(owner, repo)" 这种畸形 URL（2026-10-22 修复）
    /// </summary>
    internal static string BuildGitUrl(string owner, string repo) =>
        $"https://github.com/{owner}/{repo}.git";

    /// <summary>git 子进程等待上限：clone 卡住时不能无限等待</summary>
    private const int GitTimeoutSeconds = 300;

    private static async Task<(int Code, string Output, string Error)> RunGitAsync(
        IReadOnlyList<string> args,
        CancellationToken ct)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "git",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        // 逐项传参：refName/gitUrl 直接来自用户输入，拼字符串会被 shell 或 git
        // 当成额外选项解析（ArgumentList 不做 shell 展开）
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(GitTimeoutSeconds));

        using var process = System.Diagnostics.Process.Start(psi)
            ?? throw new InvalidOperationException("无法启动 git 进程（git 是否已安装？）");

        // 双流并发读取：顺序读 stdout 再读 stderr，在 stderr 写满管道缓冲区时会死锁
        var outputTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errorTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            if (ct.IsCancellationRequested)
            {
                ct.ThrowIfCancellationRequested();
            }

            throw new InvalidOperationException(
                $"git 命令超时（{GitTimeoutSeconds}s，进程已终止）: git {string.Join(' ', args)}");
        }

        return (process.ExitCode, await outputTask.ConfigureAwait(false), await errorTask.ConfigureAwait(false));
    }

    private static void TryKill(System.Diagnostics.Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            // 进程已退出或平台不支持 Kill(true)：无需处理，调用方按超时/取消上报
        }
    }

    /// <summary>
    /// git 参数安全校验：ArgumentList 已经阻断 shell 注入，但以 '-' 开头的值仍会被
    /// git 当成选项（如 <c>--upload-pack=...</c>），必须显式拒绝。
    /// </summary>
    private static void ValidateGitValue(string label, string value)
    {
        if (value.Length == 0 || value[0] == '-')
        {
            throw new ArgumentException($"无效的 {label}: {value}");
        }

        if (value.Any(char.IsWhiteSpace) || value.Contains('\u0000', StringComparison.Ordinal))
        {
            throw new ArgumentException($"无效的 {label}（含空白或控制字符）: {value}");
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        foreach (var dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, dir);
            if (IsGitMetadataPath(rel))
            {
                continue; // 不搬运 git 元数据
            }
            Directory.CreateDirectory(Path.Combine(target, rel));
        }
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, file);
            if (IsGitMetadataPath(rel))
            {
                continue;
            }
            File.Copy(file, Path.Combine(target, rel), overwrite: true);
        }
    }

    /// <summary>
    /// 是否为 git 元数据路径（精确段比较）：原实现用 <c>StartsWith(".git")</c>
    /// 前缀判定，把 <c>.github</c>、<c>.gitignore</c> 等正常文件也当元数据丢弃
    ///（B0.6 修复）。只跳过路径中真正名为 <c>.git</c> 的目录段
    /// </summary>
    private static bool IsGitMetadataPath(string relativePath)
    {
        foreach (var segment in relativePath.Split(
                     Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (segment.Equals(".git", StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 剥离 URL 中的凭据（userinfo，如 <c>https://user:token@host/…</c>）：
    /// lockfile 是入库存档，不能写入凭据（B0.5）。scp 形式（git@host:repo）的
    /// 用户名是协议一部分，<see cref="Uri"/> 不识别该形式，原样保留
    /// </summary>
    internal static string StripCredentialsFromUrl(string url)
    {
        // 只对 http/https 剥离：这两类协议的 userinfo 是凭据；
        // ssh://git@host/… 的 git@ 是 ssh 用户名（协议一部分），剥离会破坏 URL
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == "http" || uri.Scheme == "https")
            && !string.IsNullOrEmpty(uri.UserInfo))
        {
            var builder = new UriBuilder(uri) { UserName = "", Password = "" };
            return builder.Uri.ToString();
        }
        return url;
    }

    public async ValueTask UpdateAsync(string moduleName, string? version = null, CancellationToken cancellationToken = default)
    {
        ValidateModuleName(moduleName);
        // 用户可能用 theme.toml 里的自述名（mod list 曾按它显示），实际目录是另一名字
        moduleName = await ResolveInstalledNameAsync(moduleName, cancellationToken);
        var modulePath = Path.Combine(_modulesPath, moduleName);
        if (!Directory.Exists(modulePath))
            throw new InvalidOperationException($"模块未安装: {moduleName}");
        var descriptor = await ReadModuleDescriptorAsync(modulePath, cancellationToken);

        // 已安装版本以 lockfile 为准（theme.toml 里的是主题自述版本，不是安装版本）
        var installedVersion = await GetLockVersionAsync(moduleName, cancellationToken);
        var lockSource = await GetLockSourceAsync(moduleName, cancellationToken);

        // 本地路径安装（lockfile 记 version=local，新 lockfile 另记 source=local）没有远端源
        if (installedVersion is "local" || string.Equals(lockSource, "local", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"模块 {moduleName} 为本地路径安装，无远端源，不支持 update。请先 mod remove {moduleName} 再用 mod get <新本地路径> 重新安装");
        }

        // git 来源（git URL / file:// / *.git）：重新 clone 后整树替换，HEAD 即最新。
        // 这条分支此前走不通——它按 theme.toml 的 repository 字段解析 owner/repo，
        // 而真实主题该字段常为空，于是报"无效的仓库格式"（2026-12-09 修正）
        var gitUrl = ResolveGitSource(lockSource, descriptor.Repository);
        if (gitUrl is not null)
        {
            await ReinstallFromGitAsync(gitUrl, moduleName, version, cancellationToken);
            return;
        }

        // Releases 来源：theme.toml 缺 repository 时回落到 lockfile 记的 owner/repo
        var repository = descriptor.Repository.Length > 0 ? descriptor.Repository : lockSource ?? "";
        var (owner, repo) = ParseRepository(repository);
        version ??= await GetLatestVersionAsync(owner, repo, cancellationToken);
        if (version == installedVersion)
        {
            return;
        }

        var sha256 = await DownloadModuleAsync(owner, repo, version, modulePath, moduleName, cancellationToken);
        var newDesc = new ModuleDescriptor { Name = descriptor.Name, Version = version, Repository = descriptor.Repository };
        await UpdateLockFileAsync(moduleName, newDesc, version, sha256, $"{owner}/{repo}", cancellationToken);
    }

    /// <summary>从 lockfile 的 source 与 theme.toml 的 repository 里挑出 git 形态的来源</summary>
    private static string? ResolveGitSource(string? lockSource, string descriptorRepository)
    {
        foreach (var candidate in new[] { lockSource, descriptorRepository })
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            if (candidate.Contains("://", StringComparison.Ordinal) ||
                candidate.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// git 来源的 update：重新 clone 到临时目录后整树替换。git 没有按主题增量更新的语义，
    /// --depth 1 的 HEAD 就是最新可用内容；refName 给定时切到该 ref。
    /// </summary>
    private async ValueTask ReinstallFromGitAsync(string gitUrl, string moduleName, string? refName, CancellationToken ct)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"flint-mod-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            ValidateGitValue("git 仓库地址", gitUrl);
            if (refName is not null)
            {
                ValidateGitValue("git ref", refName);
            }

            var cloneArgs = new List<string> { "clone", "--depth", "1", "--quiet" };
            if (refName is not null)
            {
                cloneArgs.Add("--branch");
                cloneArgs.Add(refName);
            }

            cloneArgs.Add(gitUrl);
            cloneArgs.Add(tempDir);
            var (code, output, error) = await RunGitAsync(cloneArgs, ct);
            if (code != 0)
            {
                throw new InvalidOperationException($"git clone 失败（{gitUrl}@{refName ?? "默认分支"}）: {error}{output}");
            }

            var modulePath = Path.Combine(_modulesPath, moduleName);
            Directory.CreateDirectory(_modulesPath);
            // 原子换入（B0.6）：先完整拷贝到 staging，再移动旧目录为 backup、
            // 换入新目录；换入失败恢复旧版本。原实现"先删后拷"在拷贝失败时
            // 留下"旧已删新未装"的破坏现场
            var stagingPath = modulePath + $".new-{Guid.NewGuid():N}";
            var backupPath = modulePath + $".old-{Guid.NewGuid():N}";
            try
            {
                CopyDirectory(tempDir, stagingPath);
                var hadOld = Directory.Exists(modulePath);
                if (hadOld)
                {
                    Directory.Move(modulePath, backupPath);
                }
                try
                {
                    Directory.Move(stagingPath, modulePath);
                }
                catch
                {
                    if (hadOld && !Directory.Exists(modulePath))
                    {
                        Directory.Move(backupPath, modulePath);
                    }
                    throw;
                }
                if (hadOld)
                {
                    TryDeleteDirectory(backupPath);
                }
            }
            finally
            {
                TryDeleteDirectory(stagingPath);
            }

            var headSha = "unknown";
            try
            {
                var (_, shaOut, _) = await RunGitAsync(["-C", tempDir, "rev-parse", "HEAD"], ct);
                var trimmed = shaOut.Trim();
                if (trimmed.Length > 0)
                {
                    headSha = trimmed[..Math.Min(12, trimmed.Length)];
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }

            var verified = await ReadModuleDescriptorAsync(modulePath, ct);
            await UpdateLockFileAsync(moduleName, verified, refName ?? headSha, headSha, gitUrl, ct);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    private async Task<string?> GetLockSourceAsync(string moduleName, CancellationToken ct)
    {
        if (!File.Exists(_lockFilePath))
        {
            return null;
        }

        var content = await File.ReadAllTextAsync(_lockFilePath, ct);
        if (TomlynCompat.TryParseTable(content) is not TomlTable lockData)
        {
            return null;
        }

        if (lockData.TryGetValue(moduleName, out var entry) && entry is TomlTable table &&
            table.TryGetValue("source", out var source))
        {
            return source?.ToString();
        }

        return null;
    }

    public async ValueTask<IReadOnlyList<ModuleDescriptor>> ListAsync(CancellationToken cancellationToken = default)
    {
        var modules = new List<ModuleDescriptor>();
        if (!Directory.Exists(_modulesPath))
            return modules;
        foreach (var dir in Directory.GetDirectories(_modulesPath))
        {
            // 损坏的模块目录（缺 theme.toml）跳过但保留其他条目，不让整个列表失败
            try
            {
                var descriptor = await ReadModuleDescriptorAsync(dir, cancellationToken);
                // 版本取 lockfile 记录的**实际安装版本**（theme.toml 的 version 只是
                // 主题自述：第三方主题普遍没有该字段，读出来是默认 1.0.0，而实际装的是
                // v4.2.6 这类 tag）。Name 保留自述名供人读，LocalPath 供调用方显示目录名
                var installedVersion = await GetLockVersionAsync(
                    Path.GetFileName(dir), cancellationToken);
                modules.Add(new ModuleDescriptor
                {
                    Name = descriptor.Name,
                    Version = installedVersion ?? descriptor.Version,
                    Repository = StripCredentialsFromUrl(descriptor.Repository),
                    Description = descriptor.Description,
                    License = descriptor.License,
                    MinVersion = descriptor.MinVersion,
                    Tags = descriptor.Tags,
                    LocalPath = dir
                });
            }
            catch (Exception ex) when (ex is IOException or TomlException) { }
        }
        return modules;
    }

    public async ValueTask InitAsync(string path, CancellationToken cancellationToken = default)
    {
        var configPath = Path.Combine(path, "Flint.toml");
        if (!File.Exists(configPath))
            await File.WriteAllTextAsync(configPath, "# Flint 站点配置\n\n[module]\n", cancellationToken);
        var themesPath = Path.Combine(path, "themes");
        if (!Directory.Exists(themesPath))
            Directory.CreateDirectory(themesPath);
    }

    public async ValueTask RemoveAsync(string moduleName, CancellationToken cancellationToken = default)
    {
        // 模块名来自 CLI 参数：themes/.. 会把删除目标解析为站点根，递归删除不可逆
        ValidateModuleName(moduleName);
        moduleName = await ResolveInstalledNameAsync(moduleName, cancellationToken);
        var modulePath = Path.Combine(_modulesPath, moduleName);
        if (!Directory.Exists(modulePath))
            throw new InvalidOperationException($"模块未安装: {moduleName}");
        Directory.Delete(modulePath, recursive: true);
        await RemoveFromLockFileAsync(moduleName, cancellationToken);
    }

    /// <summary>
    /// 把用户输入的名字解析成实际安装目录名。目录名是身份（`theme = "&lt;目录名&gt;"`、
    /// lockfile 键、remove/update 的目标共用它）；若按目录名找不到，再按 theme.toml
    /// 的自述名反查一次——兼容 git 安装（目录名取自 theme.toml）与 zip 安装
    /// （目录名取自仓库名）两种形态下的用户输入
    /// </summary>
    private async ValueTask<string> ResolveInstalledNameAsync(string moduleName, CancellationToken ct)
    {
        if (Directory.Exists(Path.Combine(_modulesPath, moduleName)) || !Directory.Exists(_modulesPath))
        {
            return moduleName;
        }

        foreach (var dir in Directory.GetDirectories(_modulesPath))
        {
            try
            {
                var descriptor = await ReadModuleDescriptorAsync(dir, ct);
                if (string.Equals(descriptor.Name, moduleName, StringComparison.OrdinalIgnoreCase))
                {
                    return Path.GetFileName(dir);
                }
            }
            catch (Exception ex) when (ex is IOException or TomlException)
            {
                // 损坏目录跳过：反查失败按"未安装"报错，由调用方给出可读消息
            }
        }

        return moduleName;
    }

    /// <summary>模块名必须为安全文件名段（拒绝路径分隔符与 . / .. 父目录引用）</summary>
    private static void ValidateModuleName(string moduleName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleName);
        if (!ModuleNameRegex().IsMatch(moduleName))
        {
            throw new ArgumentException($"无效的模块名: {moduleName}");
        }
    }

    /// <summary>
    /// 由安装来源推导安装目录名。目录名即身份（<c>theme = "&lt;目录名&gt;"</c>、lockfile
    /// 键、remove/update 目标共用），不能取 theme.toml 的自述名：真实 Hugo 主题普遍写
    /// 人类可读名（"Ananke Theme for Hugo"），含空格与大写，既过不了文件名安全校验，
    /// 也会让 zip/git 两种安装形态落到不同目录（2026-12-09 修正）。
    /// </summary>
    private static string DeriveInstallName(string source)
    {
        string baseName;
        if (Directory.Exists(source))
        {
            baseName = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(source)));
        }
        else
        {
            var trimmed = source.TrimEnd('/');
            if (trimmed.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed[..^4];
            }

            var separator = trimmed.LastIndexOfAny(['/', ':']);
            baseName = separator >= 0 ? trimmed[(separator + 1)..] : trimmed;
        }

        return SanitizeName(baseName);
    }

    /// <summary>把来源名规范成安全文件名段：非法字符折叠为单连字符，保留大小写与已有分隔符</summary>
    private static string SanitizeName(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.')
            {
                sb.Append(ch);
            }
            else if (sb.Length > 0 && sb[^1] != '-')
            {
                sb.Append('-');
            }
        }

        var sanitized = sb.ToString().Trim('-', '.');
        return sanitized.Length > 0 ? sanitized : "module";
    }

    private static (string owner, string repo) ParseRepository(string repository)
    {
        repository = repository.Replace("https://", "").Replace("http://", "").Replace("github.com/", "").TrimEnd('/');
        // 校验 owner/repo 字符集：防止 ?、#、../ 之类注入 URL 与路径
        if (!RepoPathRegex().IsMatch(repository))
            throw new ArgumentException($"无效的仓库格式（应为 owner/repo）: {repository}");
        var parts = repository.Split('/');
        if (parts.Length != 2 || parts.Any(p => p is "." or ".."))
            throw new ArgumentException($"无效的仓库格式（应为 owner/repo）: {repository}");
        return (parts[0], parts[1]);
    }

    private async Task<string?> GetLockVersionAsync(string moduleName, CancellationToken ct)
    {
        if (!File.Exists(_lockFilePath))
            return null;
        var content = await File.ReadAllTextAsync(_lockFilePath, ct);
        if (TomlynCompat.TryParseTable(content) is not TomlTable lockData)
            return null;
        if (lockData.TryGetValue(moduleName, out var entry) && entry is TomlTable table &&
            table.TryGetValue("version", out var version))
        {
            return version?.ToString();
        }
        return null;
    }

    /// <summary>
    /// 获取最新 release 版本。失败显式抛出：静默回退 main 会把任意时刻的 HEAD 当成稳定版安装。
    /// </summary>
    private async Task<string> GetLatestVersionAsync(string owner, string repo, CancellationToken ct)
    {
        var response = await _httpClient.GetStringAsync(
            new Uri($"https://api.github.com/repos/{owner}/{repo}/releases/latest"), ct);
        using var json = JsonDocument.Parse(response);
        var tag = json.RootElement.GetProperty("tag_name").GetString();
        if (string.IsNullOrEmpty(tag))
        {
            throw new InvalidOperationException($"仓库 {owner}/{repo} 的最新 release 缺少 tag_name，请显式指定版本（--version）");
        }
        return tag;
    }

    /// <summary>
    /// 下载并解压模块到目标路径，返回包内容的 SHA256（写入 lockfile 供完整性校验）。
    /// 落盘前先做 lockfile 比对：同一版本重装时包内容必须与上次记录一致，
    /// 否则拒绝安装（上游重打 tag = 供应链篡改）。
    /// </summary>
    private async Task<string> DownloadModuleAsync(
        string owner, string repo, string version, string targetPath, string lockKey, CancellationToken ct)
    {
        // version 可能来自 CLI --version：未经校验直接拼进下载 URL 是注入点
        if (!VersionRegex().IsMatch(version))
        {
            throw new ArgumentException($"无效的版本号: {version}");
        }
        var zipData = await DownloadZipWithLimitAsync(
            new Uri($"https://github.com/{owner}/{repo}/archive/refs/tags/{version}.zip"), ct);

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(zipData));
        await VerifyAgainstLockAsync(lockKey, version, sha256, ct);

        await Task.Run(() => ExtractModule(zipData, targetPath, ct), ct);
        return sha256;
    }

    /// <summary>
    /// lockfile 完整性校验：条目存在且版本一致时才比对（首次安装/换版本无记录即跳过）。
    /// <c>sha256</c> 字段在 git/本地安装里记的是短 SHA 或 "local"，那些形态不参与比对。
    /// </summary>
    internal async Task VerifyAgainstLockAsync(string lockKey, string version, string sha256, CancellationToken ct)
    {
        if (!File.Exists(_lockFilePath))
        {
            return;
        }

        var content = await File.ReadAllTextAsync(_lockFilePath, ct);
        if (TomlynCompat.TryParseTable(content) is not TomlTable lockData ||
            !lockData.TryGetValue(lockKey, out var entry) || entry is not TomlTable table)
        {
            return;
        }

        if (!table.TryGetValue("version", out var recordedVersion) ||
            !string.Equals(recordedVersion?.ToString(), version, StringComparison.Ordinal))
        {
            return;
        }

        if (!table.TryGetValue("sha256", out var recordedSha))
        {
            return;
        }

        var expected = recordedSha?.ToString();
        if (string.IsNullOrEmpty(expected) || expected is "unknown" or "local")
        {
            return;
        }

        if (!string.Equals(expected, sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"模块 {lockKey}@{version} 的内容哈希与 lockfile 记录不符：" +
                $"记录 {expected[..Math.Min(12, expected.Length)]}…，实际 {sha256[..12]}…。" +
                "上游包可能被替换；确认无误后删除 lockfile 对应条目再重装以重新固定。");
        }
    }

    /// <summary>
    /// 流式下载 zip 并强制大小上限（GetByteArrayAsync 无上限，超大响应会耗尽内存）
    /// </summary>
    private async Task<byte[]> DownloadZipWithLimitAsync(Uri uri, CancellationToken ct)
    {
        using var response = await _httpClient.GetAsync(uri, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength is > MaxDownloadBytes)
        {
            throw new InvalidOperationException($"下载超过大小上限 ({MaxDownloadBytes / (1024 * 1024)}MB): {uri}");
        }

        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            total += read;
            if (total > MaxDownloadBytes)
            {
                throw new InvalidOperationException($"下载超过大小上限 ({MaxDownloadBytes / (1024 * 1024)}MB): {uri}");
            }
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }
        return buffer.ToArray();
    }

    /// <summary>解压后总字节上限（zip bomb 防护；下载上限只管压缩体，不管展开体）</summary>
    private const long MaxExtractedBytes = 512L * 1024 * 1024;

    /// <summary>解压条目数上限（防海量小文件条目耗尽 inode/句柄）</summary>
    private const int MaxExtractedEntries = 20_000;

    /// <summary>
    /// 原子解压：先解压到目标目录旁的临时目录，再整体换入；失败保留原安装。
    /// 逐条目校验（zip slip 与 zip bomb）：条目路径必须落在临时目录内，
    /// 条目数与展开总字节有上限。
    /// </summary>
    /// <summary>
    /// 逐条目校验解压（zip slip 与 zip bomb）：条目路径必须落在临时目录内，
    /// 条目数与展开总字节有上限。上限做成参数便于测试用小阈值验证防护本身。
    /// </summary>
    internal static void ExtractModule(byte[] zipData, string targetPath, CancellationToken ct) =>
        ExtractModule(zipData, targetPath, MaxExtractedBytes, MaxExtractedEntries, ct);

    internal static void ExtractModule(
        byte[] zipData, string targetPath, long maxBytes, int maxEntries, CancellationToken ct)
    {
        var tempPath = targetPath + ".tmp-" + Guid.NewGuid().ToString("N");
        var backupPath = targetPath + ".old-" + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(tempPath);
            var tempFull = Path.GetFullPath(tempPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

            using (var archive = new ZipArchive(new MemoryStream(zipData), ZipArchiveMode.Read))
            {
                if (archive.Entries.Count > maxEntries)
                {
                    throw new InvalidOperationException(
                        $"压缩包条目数超过上限 ({maxEntries}): {archive.Entries.Count} 条");
                }

                long extracted = 0;
                foreach (var entry in archive.Entries)
                {
                    ct.ThrowIfCancellationRequested();

                    // 目录条目（Name 为空）无需落文件
                    if (entry.Name.Length == 0)
                    {
                        continue;
                    }

                    extracted += entry.Length;
                    if (extracted > maxBytes)
                    {
                        throw new InvalidOperationException(
                            $"压缩包展开体积超过上限 ({maxBytes} 字节)，疑似 zip bomb");
                    }

                    var destination = Path.GetFullPath(Path.Combine(tempPath, entry.FullName));
                    if (!destination.StartsWith(tempFull, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            $"压缩包条目越出目标目录（zip slip）: {entry.FullName}");
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: true);
                }
            }

            var extractedDir = Directory.GetDirectories(tempPath).FirstOrDefault() ?? tempPath;

            var hasOld = Directory.Exists(targetPath);
            if (hasOld)
                Directory.Move(targetPath, backupPath);
            try
            {
                Directory.Move(extractedDir, targetPath);
            }
            catch
            {
                // 换入失败时恢复旧安装，避免"旧已删新未装"的破坏现场
                if (hasOld && !Directory.Exists(targetPath))
                    Directory.Move(backupPath, targetPath);
                throw;
            }
            if (hasOld)
                TryDeleteDirectory(backupPath);
        }
        finally
        {
            TryDeleteDirectory(tempPath);
            TryDeleteDirectory(backupPath);
        }
    }

    /// <summary>
    /// 尽力清理临时目录：Windows 上杀软实时扫描会短暂锁住刚写入的文件
    /// （本机实测 pack-*.idx 被拒），清理失败不能把**已经成功**的安装判成失败，
    /// 残留交给系统临时目录清理
    /// </summary>
    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 锁未释放：留待系统清理
        }
    }

    private static async Task<ModuleDescriptor> ReadModuleDescriptorAsync(string modulePath, CancellationToken ct)
    {
        var configPath = Path.Combine(modulePath, "theme.toml");
        if (!File.Exists(configPath))
            configPath = Path.Combine(modulePath, "module.toml");
        if (!File.Exists(configPath))
            return new ModuleDescriptor { Name = Path.GetFileName(modulePath), Version = "unknown", Repository = "", LocalPath = modulePath };

        var content = await File.ReadAllTextAsync(configPath, ct);
        // 使用 Tomlyn 低级 API（AOT 兼容）
        var config = TomlynCompat.TryParseTable(content);
        if (config is null)
            return new ModuleDescriptor { Name = Path.GetFileName(modulePath), Version = "unknown", Repository = "", LocalPath = modulePath };
        return new ModuleDescriptor
        {
            Name = GetTomlString(config, "name") ?? Path.GetFileName(modulePath),
            Version = GetTomlString(config, "version") ?? "1.0.0",
            Repository = GetTomlString(config, "repository") ?? "",
            // A4 元数据：主题自述信息（mod list 展示 + min_version 兼容提示）
            Description = GetTomlString(config, "description"),
            License = GetTomlString(config, "license"),
            MinVersion = GetTomlString(config, "min_version"),
            Tags = GetTomlStringList(config, "tags"),

            LocalPath = modulePath
        };
    }

    private static IReadOnlyList<string> GetTomlStringList(TomlTable table, string key)
    {
        if (!table.TryGetValue(key, out var value) || value is not TomlArray array)
        {
            return [];
        }
        return array.Select(v => v?.ToString() ?? "").Where(s => s.Length > 0).ToArray();
    }

    private async Task UpdateLockFileAsync(string lockKey, ModuleDescriptor descriptor, string installedVersion, string sha256, string source, CancellationToken ct)
    {
        var lockData = new TomlTable();
        if (File.Exists(_lockFilePath))
        {
            var content = await File.ReadAllTextAsync(_lockFilePath, ct);
            if (TomlynCompat.TryParseTable(content) is TomlTable existing)
            {
                foreach (var kvp in existing)
                    lockData[kvp.Key] = kvp.Value;
            }
        }

        // 模块条目：安装版本 + 仓库 + 内容哈希（完整性校验与可复现安装的依据）。
        // 键必须用安装/更新时的模块名（repo 名）——读取（GetLockVersionAsync）与
        // 移除（RemoveFromLockFileAsync）都用该名；用第三方 theme.toml 的 name
        // 会在两者不一致时让版本锁定与移除双双失效。
        // 引号键包裹——裸键含空格/引号/点时会写出非法 TOML
        var moduleEntry = new TomlTable
        {
            ["version"] = installedVersion,
            // lockfile 入库存档：repository/source 一律剥离 userinfo 凭据（B0.5）
            ["repository"] = StripCredentialsFromUrl(descriptor.Repository),
            ["sha256"] = sha256,
            // 安装来源（git URL / owner-repo / local）：update 靠它决定从哪拉取。
            // 不能指望 theme.toml 的 repository 字段——真实主题常留空
            ["source"] = StripCredentialsFromUrl(source)
        };
        lockData[lockKey] = moduleEntry;

        // 手动序列化为 TOML（AOT 兼容）
        await File.WriteAllTextAsync(_lockFilePath, SerializeTomlTable(lockData), ct);
    }

    private async Task RemoveFromLockFileAsync(string moduleName, CancellationToken ct)
    {
        if (!File.Exists(_lockFilePath))
            return;
        var content = await File.ReadAllTextAsync(_lockFilePath, ct);
        if (TomlynCompat.TryParseTable(content) is not TomlTable lockData)
            return;

        if (lockData.Remove(moduleName))
            await File.WriteAllTextAsync(_lockFilePath, SerializeTomlTable(lockData), ct);
    }

    // AOT 兼容的辅助方法
    private static string? GetTomlString(TomlTable table, string key)
    {
        return table.TryGetValue(key, out var value) ? value?.ToString() : null;
    }

    private static string SerializeTomlTable(TomlTable table)
    {
        var sb = new StringBuilder();
        foreach (var kvp in table)
        {
            if (kvp.Value is TomlTable subTable)
            {
                // 键统一用引号键：key 可能含空格/引号/点（第三方 theme.toml 的 name），
                // 裸写含点子键会产出非法 TOML
                sb.AppendLine($"[\"{EscapeTomlString(kvp.Key)}\"]");
                foreach (var subKvp in subTable)
                {
                    sb.AppendLine($"\"{EscapeTomlString(subKvp.Key)}\" = \"{EscapeTomlString(subKvp.Value?.ToString() ?? "")}\"");
                }
                sb.AppendLine();
            }
            else
            {
                sb.AppendLine($"\"{EscapeTomlString(kvp.Key)}\" = \"{EscapeTomlString(kvp.Value?.ToString() ?? "")}\"");
            }
        }
        return sb.ToString();
    }

    private static string EscapeTomlString(string value)
    {
        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex RepoPathRegex();

    // 模块名：安全文件名段，排除 . / ..（防 themes/.. 解析为站点根后递归删除）
    [GeneratedRegex("^(?!\\.+($|[/\\\\]))[A-Za-z0-9_.-]+$")]
    private static partial Regex ModuleNameRegex();

    // 版本号：tag/参数直接拼进下载 URL，仅允许安全字符
    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex VersionRegex();

    public void Dispose() { if (!_disposed) { _disposed = true; _httpClient.Dispose(); } }
}
