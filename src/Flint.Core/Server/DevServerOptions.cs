// Flint 静态站点生成器
// 开发服务器选项

using Flint.Core.Configuration;

namespace Flint.Core.Server;

/// <summary>
/// 开发服务器选项
/// </summary>
public sealed class DevServerOptions
{
    /// <summary>
    /// 源目录路径
    /// </summary>
    public required string SourcePath { get; init; }

    /// <summary>
    /// 输出目录路径
    /// </summary>
    public required string OutputPath { get; init; }

    /// <summary>
    /// 服务器端口
    /// </summary>
    public int Port { get; init; } = 1313;

    /// <summary>
    /// 是否启用热重载
    /// </summary>
    public bool LiveReload { get; init; } = true;

    /// <summary>
    /// 是否自动打开浏览器
    /// </summary>
    public bool OpenBrowser { get; init; } = true;

    /// <summary>
    /// 是否使用 HTTPS
    /// </summary>
    public bool UseHttps { get; init; }

    /// <summary>
    /// 绑定地址
    /// </summary>
    public string BindAddress { get; init; } = "localhost";

    /// <summary>
    /// 是否包含草稿
    /// </summary>
    public bool IncludeDrafts { get; init; } = true;

    /// <summary>
    /// 是否包含未来内容
    /// </summary>
    public bool IncludeFuture { get; init; } = true;

    /// <summary>
    /// 是否启用详细日志
    /// </summary>
    public bool Verbose { get; init; }

    /// <summary>
    /// fast render mode（T4.4，默认开启，对齐 Hugo）：记录浏览器最近访问的 URL（容量 20），
    /// 模板变化的增量构建只重渲染这些页面，改模板秒刷当前页而其余页不动
    /// </summary>
    public bool FastRenderMode { get; init; } = true;

    /// <summary>
    /// 预加载的站点配置（ServeHandler 已加载时传入，避免 DevServer 首次构建
    /// 重复 AutoLoadAsync——2026-10-21 性能优化）
    /// </summary>
    public SiteConfig? PreloadedConfig { get; init; }

    /// <summary>
    /// 持久内容缓存目录（serve --cache）：首次全量构建跳过未变化文件的读盘
    /// 重解析（大语料首启省秒级）；后续增量重建不受影响（走 changedFiles
    /// 路径 + 进程内缓存）。null = 不启用（默认）
    /// </summary>
    public string? CachePath { get; init; }

    /// <summary>
    /// static/ 图片处理开关（默认 false = 原样拷贝，对齐 Hugo；
    /// build.optimizeStaticImages = true 恢复旧处理）
    /// </summary>
    public bool OptimizeStaticImages { get; init; }
}
