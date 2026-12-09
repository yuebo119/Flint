// Flint 静态站点生成器
// 模块安装名推导测试
//
// 回归防护（2026-12-09）：安装目录名此前取自 theme.toml 的自述名。真实 Hugo 主题
// 普遍写人类可读名（Ananke 的 "Ananke Theme for Hugo"、bearblog 的 "Hugo Bear Blog"），
// 含空格与大写，过不了文件名安全校验，于是 `mod get` 对这类主题直接失败
// （"无效的模块名: Ananke Theme for Hugo"）。
// 契约：目录名即身份，取安装来源（仓库名 / 源目录名）并规范为安全文件名段；
// 自述名只用于展示，与 zip/Releases 安装形态的既有契约一致。
// 另：lockfile 新增 source 字段，file:// 与 git 来源的 update 不再依赖 theme.toml
// 里常为空的 repository 字段。

using AwesomeAssertions;
using Flint.Core.Modules;
using Xunit;

namespace Flint.Core.Tests.Modules;

public sealed class ModuleNamingTests : IDisposable
{
    private readonly string _testDir;
    private readonly ModuleManager _manager;

    public ModuleNamingTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"Flint_mod_name_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _manager = new ModuleManager(_testDir);
    }

    public void Dispose()
    {
        _manager.Dispose();
        if (Directory.Exists(_testDir))
        {
            Directory.Delete(_testDir, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    private static string CreateTheme(string path, string selfReportedName)
    {
        Directory.CreateDirectory(Path.Combine(path, "layouts"));
        File.WriteAllText(Path.Combine(path, "theme.toml"),
            $"name = \"{selfReportedName}\"\nversion = \"1.0.0\"\n");
        File.WriteAllText(Path.Combine(path, "layouts", "single.html"), "S={{ page.title }}");
        return path;
    }

    [Fact]
    public async Task 本地安装_自述名含空格时按源目录名落盘且安装成功()
    {
        var source = CreateTheme(Path.Combine(_testDir, "ananke-theme"), "Ananke Theme for Hugo");

        var descriptor = await _manager.GetAsync(source);

        // 自述名保留给展示，目录名取源目录名
        descriptor.Name.Should().Be("Ananke Theme for Hugo");
        descriptor.LocalPath.Should().NotBeNull();
        Path.GetFileName(descriptor.LocalPath!).Should().Be("ananke-theme");
        File.Exists(Path.Combine(descriptor.LocalPath!, "theme.toml")).Should().BeTrue();
    }

    [Fact]
    public async Task 源目录名含空格时规范为连字符目录名()
    {
        var source = CreateTheme(Path.Combine(_testDir, "my ananke theme"), "Ananke Theme for Hugo");

        var descriptor = await _manager.GetAsync(source);

        descriptor.LocalPath.Should().NotBeNull();
        Path.GetFileName(descriptor.LocalPath!).Should().Be("my-ananke-theme");
        File.Exists(Path.Combine(descriptor.LocalPath!, "theme.toml")).Should().BeTrue();
    }

    [Fact]
    public async Task lockfile键与source字段使用安装名且记录local来源()
    {
        var source = CreateTheme(Path.Combine(_testDir, "ananke-theme"), "Ananke Theme for Hugo");

        await _manager.GetAsync(source);

        var lockContent = File.ReadAllText(Path.Combine(_testDir, "Flint.lock"));
        lockContent.Should().Contain("ananke-theme");
        lockContent.Should().Contain("\"source\" = \"local\"");
    }

    [Fact]
    public async Task list展示自述名且LocalPath指向安装目录()
    {
        var source = CreateTheme(Path.Combine(_testDir, "ananke-theme"), "Ananke Theme for Hugo");
        await _manager.GetAsync(source);

        var modules = await _manager.ListAsync();

        var module = Assert.Single(modules);
        module.Name.Should().Be("Ananke Theme for Hugo");
        Path.GetFileName(module.LocalPath).Should().Be("ananke-theme");
    }

    [Fact]
    public async Task remove按目录名可移除含空格自述名的模块()
    {
        var source = CreateTheme(Path.Combine(_testDir, "ananke-theme"), "Ananke Theme for Hugo");
        await _manager.GetAsync(source);

        await _manager.RemoveAsync("ananke-theme");

        Directory.Exists(Path.Combine(_testDir, "themes", "ananke-theme")).Should().BeFalse();
        var lockPath = Path.Combine(_testDir, "Flint.lock");
        if (File.Exists(lockPath))
        {
            File.ReadAllText(lockPath).Should().NotContain("ananke-theme");
        }
    }

    [Fact]
    public async Task 本地安装的update给出明确指引而非空仓库格式错误()
    {
        var source = CreateTheme(Path.Combine(_testDir, "ananke-theme"), "Ananke Theme for Hugo");
        await _manager.GetAsync(source);

        var act = () => _manager.UpdateAsync("ananke-theme").AsTask();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        ex.Message.Should().Contain("本地路径安装");
        ex.Message.Should().NotContain("无效的仓库格式");
    }

    // 与 ModuleManagerSourceTests 同一环境限制：测试进程内 git clone 写新 pack 文件
    // 会被杀软实时扫描锁拒绝；bash 手动同操作成功。环境排查后移除 Skip
    [Fact(Skip = "环境依赖：测试进程内 git clone 写 pack 被 deny（杀软锁），待环境排查")]
    public async Task git来源的update按lockfile记录的source重新克隆()
    {
        var repoDir = CreateTheme(Path.Combine(_testDir, "srcrepo"), "Ananke Theme for Hugo");
        RunGit(repoDir, "init -q");
        RunGit(repoDir, "add -A");
        RunGit(repoDir, "-c user.email=t@t -c user.name=t commit -qm init");
        var url = new Uri(repoDir).AbsoluteUri + "/.git";

        var installed = await _manager.GetAsync(url);
        Path.GetFileName(installed.LocalPath).Should().Be("srcrepo");

        // 远端加一个提交后 update 应拉到新内容
        File.WriteAllText(Path.Combine(repoDir, "layouts", "extra.html"), "new");
        RunGit(repoDir, "add -A");
        RunGit(repoDir, "-c user.email=t@t -c user.name=t commit -qm second");

        await _manager.UpdateAsync("srcrepo");

        File.Exists(Path.Combine(_testDir, "themes", "srcrepo", "layouts", "extra.html"))
            .Should().BeTrue("update 应重新克隆并替换目录内容");
    }

    private static void RunGit(string workingDir, string arguments)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "git",
            Arguments = $"-C \"{workingDir}\" {arguments}",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.WaitForExit(30000);
        if (p.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {arguments} 失败: {p.StandardError.ReadToEnd()}");
        }
    }
}
