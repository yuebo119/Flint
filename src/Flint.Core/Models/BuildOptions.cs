// Flint 静态站点生成器
// 构建选项类型

using Flint.Core.Configuration;

namespace Flint.Core.Models;

/// <summary>
/// 构建选项
/// </summary>
public sealed class BuildOptions
{
    /// <summary>
    /// 源目录路径
    /// </summary>
    public required string SourcePath { get; init; }

    /// <summary>
    /// 缺失模板的处理哲学（对齐讨论：Flint fail-fast vs Hugo 宽容降级）：
    /// Error（默认）构建失败暴露问题；Skip 跳过缺模板页面继续（真实大站点
    /// 声明自定义 layout 依赖原主题时不阻塞全站）
    /// </summary>
    public MissingLayoutBehavior MissingLayout { get; init; } = MissingLayoutBehavior.Error;

    /// <summary>
    /// 输出目录路径
    /// </summary>
    public required string OutputPath { get; init; }

    /// <summary>
    /// 是否压缩输出
    /// </summary>
    public bool Minify { get; init; }

    /// <summary>
    /// 是否包含草稿
    /// </summary>
    public bool IncludeDrafts { get; init; }

    /// <summary>
    /// 是否包含未来日期的内容
    /// </summary>
    public bool IncludeFuture { get; init; }

    /// <summary>
    /// 是否包含过期内容
    /// </summary>
    public bool IncludeExpired { get; init; }

    /// <summary>
    /// 环境名称（development、production 等）
    /// </summary>
    public string? Environment { get; init; }

    /// <summary>
    /// 并行度（默认为 CPU 核心数）
    /// </summary>
    public int Parallelism { get; init; } = System.Environment.ProcessorCount;

    /// <summary>
    /// 是否启用缓存
    /// </summary>
    public bool EnableCache { get; init; } = true;

    /// <summary>
    /// 最近访问的站点 URL 集合（T4.4 fast render mode）：
    /// 模板变化的增量构建只重渲染这些 URL 对应的页面；
    /// null 或空集时不裁剪（保守完整增量）
    /// </summary>
    public IReadOnlySet<string>? PreferredUrls { get; init; }

    /// <summary>
    /// 缓存目录路径
    /// </summary>
    public string? CachePath { get; init; }

    /// <summary>
    /// 是否对 static/ 下的图片走处理管线（默认 <c>false</c>：static 原样拷贝，
    /// 对齐 Hugo 语义；<c>build.optimizeStaticImages = true</c> 恢复旧行为）
    /// </summary>
    public bool OptimizeStaticImages { get; init; }

    /// <summary>
    /// 是否在构建前清理输出目录（对齐 Hugo 语义：默认 <c>false</c> 不清理，
    /// <c>--clean</c> 按需全量重建）。历史默认 <c>true</c> 使每次构建
    /// 先递归删除再重写整个输出目录——实测 300 篇站点该删除段
    /// 135~420ms、万页语料按微基准推算约 3s，与写盘本身同量级，
    /// 且与 USAGE.md 文档契约及 Hugo 默认行为矛盾（2026-10-22 修正）
    /// </summary>
    public bool CleanOutput { get; init; }

    /// <summary>
    /// 是否生成 Source Map
    /// </summary>
    public bool GenerateSourceMaps { get; init; }

    /// <summary>
    /// 基础 URL（覆盖配置文件）
    /// </summary>
    public string? BaseUrl { get; init; }

    /// <summary>
    /// 是否启用详细日志
    /// </summary>
    public bool Verbose { get; init; }

    /// <summary>
    /// 是否启用调试模式
    /// </summary>
    public bool Debug { get; init; }

    /// <summary>
    /// 预加载的站点配置（CLI 装配处已 AutoLoadAsync 时传入，避免 SiteBuilder
    /// 重复加载——2026-10-21 性能优化：此前 BuildHandler 与 SiteBuilder 各
    /// 加载一遍，300 篇站点的配置阶段 149ms 中约一半是重复加载的固定开销）。
    /// null 时 SiteBuilder 自行加载（API 直调路径）
    /// </summary>
    public SiteConfig? PreloadedConfig { get; init; }
}

/// <summary>
/// 缺失模板行为
/// </summary>
public enum MissingLayoutBehavior
{
    /// <summary>构建失败（默认，fail-fast）</summary>
    Error,
    /// <summary>跳过该页继续构建（对齐 Hugo 大规模宽容语义）</summary>
    Skip
}
