// Flint 静态站点生成器
// Sass 跨文件依赖缓存键（B1.5 / D08）：入口内容未变、只改同目录 _variables.scss 时，
// 缓存键必须失效并产出新 CSS。修复前键只含入口内容哈希 → 命中旧缓存 → 陈旧 CSS。

#pragma warning disable CA1707 // 测试方法下划线命名
#pragma warning disable CA2007 // 测试代码不需要 ConfigureAwait
#pragma warning disable CA2000 // 测试代码不需要处理全部 Dispose

using Flint.Core.Assets;
using Flint.Core.Models;
using Xunit;

namespace Flint.Core.Tests.Assets;

/// <summary>Sass 依赖摘要进缓存键</summary>
public sealed class AssetPipelineSassDependencyTests : IDisposable
{
    private readonly string _dir;

    public AssetPipelineSassDependencyTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"flint-sass-deps-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch
        {
            // 忽略清理错误
        }
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task 改被导入的变量文件后主CSS不再命中旧缓存()
    {
        var mainPath = Path.Combine(_dir, "main.scss");
        var variablesPath = Path.Combine(_dir, "_variables.scss");
        File.WriteAllText(mainPath, "@import 'variables';\nbody { color: $primary; }\n");
        File.WriteAllText(variablesPath, "$primary: red;\n");

        using var compiler = new SassCompiler();
        var pipeline = new AssetPipeline(
            new AssetPipelineOptions
            {
                EnableMemoryCache = true,
                EnablePersistentCache = false,
                CompileSass = true
            },
            sassCompiler: compiler);

        var entryBytes = File.ReadAllBytes(mainPath);
        AssetFile CreateEntry() => new()
        {
            SourcePath = mainPath,
            MediaType = "text/x-scss",
            Content = entryBytes,
            ModifiedTime = File.GetLastWriteTimeUtc(mainPath)
        };

        var first = await pipeline.ProcessAsync(CreateEntry());
        Assert.Contains("red", System.Text.Encoding.UTF8.GetString(first.Content.Span), StringComparison.Ordinal);

        // 只改依赖（入口字节不变）——同一 pipeline 实例会走内存缓存
        File.WriteAllText(variablesPath, "$primary: blue;\n");
        var second = await pipeline.ProcessAsync(CreateEntry());

        var css = System.Text.Encoding.UTF8.GetString(second.Content.Span);
        Assert.Contains("blue", css, StringComparison.Ordinal);
        Assert.DoesNotContain("red", css, StringComparison.Ordinal);
    }
}
