# Flint.Core API 参考（完整成员清单）

> 本文件由 `scripts/api-extract.cs` 从源码自动生成，请勿手改。
> 重新生成命令见 `docs/API.md` 文末；手写指南与扩展说明见 `docs/API.md`。

> 生成时间：2026-12-10；源目录：`src/Flint.Core`；规模：131 个源文件，253 个 public 类型，1216 个 public 成员。

## Flint.Core

### `FlintInfo` (class)

Flint 版本和元数据信息

| 成员 | 种类 | 说明 |
|---|---|---|
| `public const string ProductName = "Flint"` | field | 产品名称 |
| `public const string Description = "下一代高性能静态站点生成器"` | field | 产品描述 |
| `public static string Version` | property | 当前版本——单源取自 Directory.Build.props 的 <Version>（编译期写入程序集元数据）， 升版本只改 props 一处，勿在此手写常量 |
| `public const string Runtime = ".NET 11"` | field | 目标运行时（须与 Directory.Build.props 的 TargetFramework 同步） |
| `public static string VersionInfo` | property | 获取完整的版本信息字符串 |
| `public static string DetailedVersionInfo` | property | 获取详细的版本信息 |

## Flint.Core.Abstractions

### `BundleOptions` (class)

JavaScript 打包选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool Minify` | property | 是否压缩 |
| `public bool GenerateSourceMap` | property | 是否生成 Source Map |
| `public string Target` | property | 目标 ES 版本 |
| `public JsOutputFormat Format` | property | 输出格式 |
| `public IReadOnlyList<string> External` | property | 外部依赖（不打包） |
| `public bool TreeShaking` | property | 是否启用 Tree Shaking |

### `CacheStatistics` (record struct)

缓存统计信息

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required int ItemCount` | property | 缓存项数量 |
| `public required long TotalSize` | property | 缓存大小（字节） |
| `public required long HitCount` | property | 命中次数 |
| `public required long MissCount` | property | 未命中次数 |
| `public double HitRate` | property | 命中率 |

### `FileChangeEvent` (record struct)

文件变化事件

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Path` | property | 文件路径 |
| `public required FileChangeType ChangeType` | property | 变化类型 |
| `public required DateTimeOffset Timestamp` | property | 事件时间戳 |
| `public string? OldPath` | property | 旧路径（重命名时使用） |

### `FileChangeType` (enum)

文件变化类型

| 成员 | 种类 | 说明 |
|---|---|---|
| `Created` | enum value | 文件创建 |
| `Modified` | enum value | 文件修改 |
| `Deleted` | enum value | 文件删除 |
| `Renamed` | enum value | 文件重命名 |

### `IAssetPipeline` (interface)

资源处理管道接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<ProcessedAsset> ProcessAsync(AssetFile asset, CancellationToken cancellationToken = default)` | method | 处理单个资源 |
| `ValueTask<IReadOnlyList<ProcessedAsset>> ProcessBatchAsync(IReadOnlyList<AssetFile> assets, CancellationToken cancellationToken = default)` | method | 批量处理资源 |
| `IAsyncEnumerable<ProcessedAsset> ProcessStreamAsync(IAsyncEnumerable<AssetFile> assets, CancellationToken cancellationToken = default)` | method | 流式处理资源 |

### `IConfigLoader` (interface)

配置加载器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<SiteConfig> LoadAsync(string configPath, CancellationToken cancellationToken = default)` | method | 加载站点配置 |
| `SiteConfig Load(string configPath)` | method | 同步加载配置 |
| `ValueTask<SiteConfig> AutoLoadAsync(string directory, CancellationToken cancellationToken = default)` | method | 自动检测并加载配置文件 |
| `ValueTask SaveAsync(SiteConfig config, string configPath, ConfigFormat format = ConfigFormat.Toml, CancellationToken cancellationToken = default)` | method | 保存配置到文件 |

### `IConfigValidator` (interface)

配置验证器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValidationResult Validate(SiteConfig config)` | method | 验证配置 |

### `IContentAddressableCache` (interface)

内容寻址缓存接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<T?> GetAsync<T>(string contentHash, CancellationToken cancellationToken = default) where T : class` | method | 获取缓存项 |
| `ValueTask SetAsync<T>(string contentHash, T value, CancellationToken cancellationToken = default) where T : class` | method | 设置缓存项 |
| `ValueTask<bool> ContainsAsync(string contentHash, CancellationToken cancellationToken = default)` | method | 检查缓存项是否存在 |
| `ValueTask<bool> RemoveAsync(string contentHash, CancellationToken cancellationToken = default)` | method | 删除缓存项 |
| `ValueTask ClearAsync(CancellationToken cancellationToken = default)` | method | 清空缓存 |
| `CacheStatistics GetStatistics()` | method | 获取缓存统计信息 |

### `IContentParser` (interface)

内容解析器接口 负责解析 Markdown 文件并生成 ParsedContent

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<ParsedContent> ParseAsync(ContentFile file, CancellationToken cancellationToken = default)` | method | 异步解析内容文件 |
| `ParsedContent Parse(ContentFile file)` | method | 同步解析内容：仅供**同步测试上下文**（FsCheck Property 等无法 async 化的场景） 使用，生产管线一律走 ParseAsync。 解析全程 CPU 操作，ValueTask 同步完成，GetResult 无线程阻塞 |
| `IAsyncEnumerable<ParsedContent> ParseBatchAsync(IEnumerable<ContentFile> files, CancellationToken cancellationToken = default)` | method | 批量解析内容文件 |
| `Content.Shortcodes.ShortcodeProcessor ShortcodeProcessor` | property | 获取短代码处理器（用于注册站点级/自定义短代码） |

### `IDevServer` (interface)

开发服务器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `Task StartAsync(DevServerOptions options, CancellationToken cancellationToken = default)` | method | 启动开发服务器 |
| `Task StopAsync(CancellationToken cancellationToken = default)` | method | 停止开发服务器 |
| `bool IsRunning` | property | 服务器是否正在运行 |
| `string? ServerUrl` | property | 服务器 URL |

### `IFileWatcher` (interface : IDisposable)

文件监视器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `IAsyncEnumerable<FileChangeEvent> WatchAsync(string path, CancellationToken cancellationToken = default)` | method | 监视文件变化 |
| `void Start(string path)` | method | 开始监视 |
| `void Stop()` | method | 停止监视 |

### `IFrontMatterParser` (interface)

Front Matter 解析器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `bool TryParse(ReadOnlySpan<char> content, out FrontMatter? frontMatter, out ReadOnlySpan<char> remainingContent, TimeZoneInfo? siteTimeZone = null)` | method | 尝试解析 Front Matter |
| `(FrontMatter FrontMatter, string RemainingContent) Parse(string content, TimeZoneInfo? siteTimeZone = null)` | method | 解析 Front Matter（抛出异常版本） |
| `FrontMatterFormat DetectFormat(ReadOnlySpan<char> content)` | method | 检测 Front Matter 格式 |
| `string Serialize(FrontMatter frontMatter, FrontMatterFormat format = FrontMatterFormat.Yaml)` | method | 将 Front Matter 序列化为字符串 |

### `IGitDateProvider` (interface)

内容文件 git 最后提交时间提供方（Hugo :git 日期源）。 实现应在站点级缓存全量 git log 映射（一次进程调用构建），查询 O(1)。 非 git 仓库 / git 不可用时返回 null，调用方按"该源缺省"降级，不致命。

| 成员 | 种类 | 说明 |
|---|---|---|
| `DateTimeOffset? GetLastCommitTime(string filePath)` | method | 获取文件的最后一次提交修改时间 |

### `IImageProcessor` (interface)

图像处理器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<ProcessedAsset> ProcessAsync(AssetFile image, ImageProcessingOptions options, CancellationToken cancellationToken = default)` | method | 处理图像 |
| `ValueTask<IReadOnlyList<ProcessedAsset>> GenerateResponsiveAsync(AssetFile image, int[] widths, CancellationToken cancellationToken = default)` | method | 生成响应式图像 |
| `ImageInfo GetImageInfo(AssetFile image)` | method | 获取图像信息 |

### `IJavaScriptBundler` (interface)

JavaScript 打包器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<ProcessedAsset> BundleAsync(IReadOnlyList<AssetFile> scripts, BundleOptions options, CancellationToken cancellationToken = default)` | method | 打包 JavaScript 文件 |
| `ValueTask<ProcessedAsset> TranspileAsync(AssetFile script, BundleOptions options, CancellationToken cancellationToken = default)` | method | 转译单个 JavaScript 文件 |

### `ILiveReloadNotifier` (interface)

热重载通知器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask NotifyReloadAsync(CancellationToken cancellationToken = default)` | method | 通知浏览器刷新 |
| `ValueTask NotifyCssUpdateAsync(string path, CancellationToken cancellationToken = default)` | method | 通知 CSS 更新（无需完全刷新） |
| `int ConnectedClients` | property | 连接的客户端数量 |

### `IMarkdownParser` (interface)

Markdown 解析器接口 负责将 Markdown 文本转换为 HTML

| 成员 | 种类 | 说明 |
|---|---|---|
| `string ToHtml(string markdown)` | method | 将 Markdown 文本解析为 HTML |
| `string ToHtml(ReadOnlySpan<char> markdown)` | method | 将 Markdown 文本解析为 HTML（使用 Span 优化） |
| `IReadOnlyList<MarkdownHeading> ExtractHeadings(string markdown)` | method | 从 Markdown 文本中提取标题列表 |
| `string ToPlainText(string markdown)` | method | 从 Markdown 文本中提取纯文本（去除所有标记） |
| `int CountWords(string markdown)` | method | 统计 Markdown 文本的字数 |
| `TimeSpan CalculateReadingTime(string markdown, int wordsPerMinute = 200)` | method | 计算预计阅读时间 |
| `IReadOnlyList<MarkdownLink> ExtractLinks(string markdown)` | method | 从 Markdown 文本中提取链接列表 |
| `IReadOnlyList<MarkdownImage> ExtractImages(string markdown)` | method | 从 Markdown 文本中提取图片列表 |
| `string GenerateTableOfContents(string markdown, int maxLevel = 3)` | method | 生成目录（Table of Contents）HTML |
| `MarkdownAnalysis Analyze(string markdown)` | method | 单次解析并产出全部派生信息（HTML/标题/链接/图片/纯文本/字数/阅读时间） 构建管线应优先使用此方法，避免对同一文档重复执行完整的 Markdown 解析 |

### `ISassCompiler` (interface)

Sass 编译器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<ProcessedAsset> CompileAsync(AssetFile sassFile, SassOptions options, CancellationToken cancellationToken = default)` | method | 编译 Sass/SCSS 文件 |

### `IShortcodeProcessor` (interface)

短代码处理器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `string Name` | property | 短代码名称 |
| `string Description` | property | 短代码描述 |
| `ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method | 处理短代码 |

### `IShortcodeRegistry` (interface)

短代码注册表接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `void Register(IShortcodeProcessor processor)` | method | 注册短代码处理器 |
| `IShortcodeProcessor? Get(string name)` | method | 获取短代码处理器 |
| `bool Contains(string name)` | method | 检查短代码是否已注册 |
| `IEnumerable<string> GetRegisteredNames()` | method | 获取所有已注册的短代码名称 |

### `ISiteBuilder` (interface)

站点构建器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<BuildResult> BuildAsync(BuildOptions options, CancellationToken cancellationToken = default)` | method | 构建站点 |
| `ValueTask<BuildResult> IncrementalBuildAsync(BuildOptions options, IReadOnlyList<string> changedFiles, CancellationToken cancellationToken = default)` | method | 增量构建 |
| `ValueTask CleanAsync(string outputPath, CancellationToken cancellationToken = default)` | method | 清理输出目录 |

### `ITemplateRenderer` (interface)

模板渲染器接口

| 成员 | 种类 | 说明 |
|---|---|---|
| `ValueTask<string> RenderAsync(string templateName, TemplateContext context, CancellationToken cancellationToken = default)` | method | 异步渲染模板 |
| `ValueTask<string> RenderPageAsync(PageTemplateQuery query, TemplateContext context, CancellationToken cancellationToken = default)` | method | 页面感知渲染（A 组查找链）：按页面特征（kind/layout/type/section/taxonomy + 输出格式）构造有序候选链，逐级解析并渲染。 对齐 Hugo lookup order 的"页面 → 模板"语义；候选链全部未命中时 回退内置模板（taxonomy/term/list），仍无则抛 TemplateNotFoundException 。 |
| `bool PageTemplateExists(PageTemplateQuery query)` | method | 页面感知的物理模板存在性（不含内置兜底模板）： 候选链命中任一物理模板即 true。用于输出格式变体产出判定。 |
| `bool TemplateExists(string templateName)` | method | 检查模板是否存在 |
| `bool TemplateFileIsEmpty(string templateName)` | method | 模板文件是否为**空文件**（0 字节）。404 这类"空模板视为缺失"的判定用它： Hugo v0.166 实测空的 404 模板不产出 404.html，而空的 single/partial 都是合法模板（主题普遍用空 hook 文件） |
| `ValueTask<string> RenderTemplateFileAsync(string filePath, TemplateContext context, CancellationToken cancellationToken = default)` | method | 渲染指定模板文件（不走模板名查找链，用于 robots.txt 等非 .html 形态辅助模板） |
| `IReadOnlyList<string> GetDependencies(string templateName)` | method | 获取模板的依赖列表 |
| `Task<int> PrecompileTemplatesAsync(CancellationToken cancellationToken = default)` | method | 预编译所有模板（可选优化：首次构建时把模板加载进内存） |
| `void InvalidateMtimeCache()` | method | 清空模板 mtime 短窗缓存（构建边界调用，保证每次构建看到模板最新状态） |
| `IReadOnlyList<Templates.TemplateResource> GeneratedResources` | property | 本构建内模板函数产生的资源产物（resources.Concat/FromString/Fingerprint 等）， 需由输出阶段写盘——否则模板引用的 RelPermalink 会 404。 非资源类渲染器实现可返回空列表 |
| `IReadOnlyList<string> DrainTemplateErrors()` | method | 取走渲染期由模板 errorf 记录的错误（取走后清空）。 对齐 Hugo 语义： errorf 只记录错误并继续渲染（页面照常产出）， 构建收尾按错误计数判定失败——见 BuiltinTemplateFunctions 的 errorf。 不汇聚模板错误的实现可返回空列表 |

### `ImageInfo` (record struct)

图像信息

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required int Width` | property | 宽度（像素） |
| `public required int Height` | property | 高度（像素） |
| `public required string Format` | property | 图像格式 |
| `public bool HasAlpha` | property | 是否有透明通道 |
| `public int BitsPerPixel` | property | 色彩深度 |
| `public double AspectRatio` | property | 宽高比 |

### `JsOutputFormat` (enum)

JavaScript 输出格式

| 成员 | 种类 | 说明 |
|---|---|---|
| `Esm` | enum value | ES 模块 |
| `Cjs` | enum value | CommonJS |
| `Iife` | enum value | 立即执行函数 |

### `MarkdownAnalysis` (record)

Markdown 单次解析的完整分析结果

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Html` | property | 渲染后的 HTML |
| `public required IReadOnlyList<MarkdownHeading> Headings` | property | 标题列表 |
| `public required IReadOnlyList<MarkdownLink> Links` | property | 链接列表 |
| `public required IReadOnlyList<MarkdownImage> Images` | property | 图片列表 |
| `public required string PlainText` | property | 纯文本（去除所有标记） |
| `public required int WordCount` | property | 字数（中英文混合统计） |
| `public required TimeSpan ReadingTime` | property | 预计阅读时间 |

### `MarkdownHeading` (class)

Markdown 标题信息

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required int Level` | property | 标题级别（1-6） |
| `public required string Text` | property | 标题文本 |
| `public required string Id` | property | 标题 ID（用于锚点链接） |
| `public int Line` | property | 标题在文档中的行号 |

### `MarkdownImage` (class)

Markdown 图片信息

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Src` | property | 图片 URL |
| `public required string Alt` | property | 图片替代文本 |
| `public string? Title` | property | 图片标题 |
| `public bool IsExternal` | property | 是否为外部图片 |

### `MarkdownLink` (class)

Markdown 链接信息

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Url` | property | 链接 URL |
| `public required string Text` | property | 链接文本 |
| `public string? Title` | property | 链接标题 |
| `public bool IsExternal` | property | 是否为外部链接 |

### `MenuCollection` (class)

菜单集合

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required IReadOnlyDictionary<string, IReadOnlyList<MenuItem>> Menus` | property | 菜单字典 |

### `MenuItem` (record)

菜单项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Name` | property | 菜单项名称 |
| `public required string URL` | property | 菜单项 URL |
| `public int Weight` | property | 菜单项权重 |
| `public string? Identifier` | property | 菜单项标识 |
| `public string? Parent` | property | 父菜单项标识 |
| `public string? Pre` | property | 前置内容 |
| `public string? Post` | property | 后置内容 |
| `public IReadOnlyList<MenuItem> Children` | property | 子菜单项 |
| `public bool HasChildren` | property | 是否有子菜单 |
| `public bool IsActive` | property | 是否为当前活动项 |
| `public bool HasPage` | property | 是否来自页面 front matter（对应 Hugo 的 MenuEntry.Page 非 nil）。 has_menu_current / is_menu_current 只对该值为 true 的菜单项 返回 true：config 定义的菜单项在 Hugo 里没有页面对象，两个函数恒 false |

### `ModuleDescriptor` (class)

模块描述

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Name` | property | 模块名称 |
| `public required string Version` | property | 模块版本 |
| `public required string Repository` | property | 模块仓库 URL |
| `public string? LocalPath` | property | 本地路径 |
| `public string? Description` | property | 主题描述（theme.toml description，A4 元数据） |
| `public string? License` | property | 许可证标识（theme.toml license，如 MIT） |
| `public string? MinVersion` | property | 主题声明的最低 Hugo 版本（theme.toml min_version；Flint 用于兼容性提示） |
| `public IReadOnlyList<string> Tags` | property | 主题标签（theme.toml tags，mod list 展示用） |

### `PageContext` (class)

页面上下文

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Title` | property | 页面标题 |
| `public string OutputFormat` | property | 本次渲染的输出格式（html/rss/json，对齐 Hugo per-output-format）； 同一页面的不同格式实例共享页面不变部分（含 Markdown 转换结果） |
| `public required string Content` | property | 页面内容（HTML） |
| `public required string Permalink` | property | 永久链接（绝对 URL） |
| `public required string RelPermalink` | property | 相对永久链接 |
| `public required DateTimeOffset Date` | property | 发布日期 |
| `public DateTimeOffset? LastMod` | property | 最后修改日期 |
| `public required IReadOnlyList<string> Tags` | property | 标签列表 |
| `public IReadOnlyList<string> Aliases` | property |  |
| `public required IReadOnlyList<string> Categories` | property | 分类列表 |
| `public required int WordCount` | property | 字数统计 |
| `public required TimeSpan ReadingTime` | property | 阅读时间 |
| `public string? Description` | property | 页面描述 |
| `public string? Summary` | property | 页面摘要 |
| `public string? ExplicitSummary` | property | front matter **显式**设置的 summary（Summary 在缺省时 会回退 description/自动截断——探针 v0.166：Hugo 的 .Params.summary 只含 显式 front matter 值，自动摘要不进 params；narrow/clarity 的 if .Params.summary 覆盖钩子依赖此判定） |
| `public PageContext? PrevPage` | property | 上一页 |
| `public PageContext? NextPage` | property | 下一页 |
| `public string? Type` | property | 页面类型 |
| `public string Kind` | property | 页面 kind（home / section / page / taxonomy / term）——模板查找链的 kind 维度与模板 .Kind 的来源。与 Type 分离：Type 保留 "front matter 显式 type ?? kind" 的既有模板语义（Hugo 中 .Kind 与 .Type 是两个独立概念，此前 Flint 用单一字段承载导致查找链无法区分） |
| `public string? DeclaredType` | property | front matter 显式声明的 type（未声明为 null）——模板查找链的 type 维度。 缺省时由 Templates.PageTemplateQuery.EffectiveType 回退到 section 名 （对齐 Hugo：type 默认取根 section 名）。Ananke 的 type: page 页面 依赖此字段命中 layouts/page/single.html |
| `public string? TaxonomyName` | property | taxonomy 名（仅 taxonomy/term 页非空，如 categories）——模板查找链的 taxonomy 维度（ layouts/{taxonomy}/terms.html 等候选级） |
| `public string? LinkTitle` | property | 链接标题（对齐 Hugo .LinkTitle：缺省回退 Title；菜单/列表常用） |
| `public bool Truncated` | property | 摘要是否被截断过（对齐 Hugo .Truncated） |
| `public string? PagePath` | property | 页面逻辑路径（对齐 Hugo .Path，如 /posts/p1；home 为 /） |
| `public string? BundleType` | property | bundle 类型（leaf/branch/single，对齐 Hugo .BundleType） |
| `public DateTimeOffset? PublishDate` | property | 发布日期（对齐 Hugo .PublishDate，缺省回退 Date） |
| `public DateTimeOffset? ExpiryDate` | property | 失效日期（对齐 Hugo .ExpiryDate） |
| `public string? Language` | property | 页面语言代码（对齐 Hugo .Page.Language；单语言站点为站点语言）。 多语言站点（0.4.0）：语言后缀文件（hello.zh-cn.md）归属后缀语言， 无后缀文件归属默认语言（languages weight 最小者） |
| `public IReadOnlyList<TranslationLink> Translations` | property | 同源翻译副本（对齐 Hugo .Page.Translations）：同目录同逻辑名、不同语言 后缀的页面互为翻译。构建装配期由 LinkTranslations 填入（internal set： 绕开 Clone 全签名扩展，装配完成后只读） |
| `public bool IsTranslated` | property | 是否有翻译副本（对齐 Hugo .Page.IsTranslated） |
| `public int FuzzyWordCount` | property | 模糊字数（对齐 Hugo .FuzzyWordCount：向上取整到百，探针 v0.166： W=17→100、W=99→100、W=100→100、W=106→200、W=1070→1100） |
| `public string? TaxonomySingular` | property | 分类单数名（对齐 Hugo .Data.Singular ） |
| `public string? TaxonomyPlural` | property | 分类复数名（对齐 Hugo .Data.Plural ） |
| `public string? Layout` | property | 页面布局 |
| `public IReadOnlyList<string> Outputs` | property | 页面输出格式（对齐 Hugo 页面级 outputs 覆盖）：空 = 按 kind 默认（html）。 非 html 格式（如 json）需存在对应输出格式变体模板（如 single.json.html） 才会产出 |
| `public string? SourcePath` | property | 源内容文件路径（用于增量构建的依赖追踪） |
| `public bool Draft` | property | 是否为草稿 |
| `public int Weight` | property | 页面权重 |
| `public IReadOnlyList<PageContext>? Pages` | property | 当前页面集合（Hugo .Pages 语义）：term 页为该词条下的页面列表； 其余页面 null——模板 page.pages 无值时应回落 site.regular_pages |
| `public IReadOnlyList<PageContext>? Sections` | property | 本页**直属**的 section 子页集合（对齐 Hugo .Sections ）：home 为一级 section 页，section 为下级 section 页，其余页面为空。与 Pages 同在站点构建的树阶段装配，随页面对象一起流动——供主题遍历站点结构 （techdoc 的菜单 partial 用 site.home.sections.by_weight ） |
| `public PaginatorView? Paginator` | property | 本页绑定的分页器（C1）：列表页的第 N 页渲染实例携带该 pager； 非列表页/非分页渲染为 null（模板 page.paginator 返回空） |
| `public string Section` | property | 页面所属一级 section 名（对齐 Hugo .Section ）：路径首段； 首页为空串。主题常用 where ... "Section" ... 做 section 过滤 |
| `public IReadOnlyList<TaxonomyTerm>? Terms` | property | taxonomy 列表页的词条集合（对齐 Hugo .Data.Terms ）：仅 taxonomy 页 非 null，供模板 page.terms 枚举词条（默认主题模板 page.pages/page.terms 依赖此二者，缺省时词条/分类页渲染为空列表） |
| `public IReadOnlyDictionary<string, MenuItemConfig>? MenuEntries` | property | 页面 front matter 声明的菜单条目（menu 标识 → 条目配置）： 供 MenuBuilder 汇入全站菜单；URL 缺省时由页面自身 RelPermalink 补齐 |
| `public IReadOnlyDictionary<string, object> Params` | property | 自定义参数 |
| `public IReadOnlyList<object> Resources` | property | 页面资源（B5.5：首次访问时枚举 bundle 目录并缓存——非 bundle 页零成本） |
| `public string TableOfContents` | property | 目录 HTML（对齐 Hugo .TableOfContents ： &lt;nav id="TableOfContents"&gt; + 层级嵌套的 &lt;ul&gt; ；层级区间由 markup.tableOfContents 配置决定， 无标题时为空串）。注意是**字符串**不是列表——主题用 replace / in 做字符串判定（Blowfish/Congo 实测）。 B5.5：首次访问时渲染并缓存——不使用 TOC 的站点不再为每页付渲染成本 （并发下可能重复计算，结果幂等，赋值原子） |
| `public IReadOnlyList<MarkdownHeading> Headings` | property | 文档标题列表（模板 .Fragments 的数据源：Identifiers / Headings / ToHTML） |
| `public string? Plain` | property | 纯文本内容 |
| `public string? RawContent` | property | 原始 Markdown 内容 |
| `public PageContext WithPages(IReadOnlyList<PageContext> pages)` | method | 以指定集合派生一个页面实例（列表页装配 .Pages 用）： 浅拷贝全部字段，仅替换 Pages |
| `public PageContext WithSections(IReadOnlyList<PageContext> sections)` | method | 以指定 section 集合派生一个页面实例（对齐 Hugo .Sections ）： 浅拷贝全部字段，仅替换 Sections |
| `public PageContext WithPaginator(PaginatorView paginator, string baseUrl)` | method | 以指定分页器派生一个页面实例（C1 分页多页）：浅拷贝全部字段， Paginator 绑定为该 pager，Permalink/RelPermalink 指向该页 （第 1 页即列表页自身 URL，与分页前一致）。 页面对象在构建内共享，分页实例必须是独立对象——不得原地修改共享实例。 <b>Pages 保持全集</b>：Hugo v0.166 实测（3 篇文章、pagerSize=2）—— tp=2 pagesLen=3 pagerItems=2 ，`/page/2/` 上同样是 `pagesLen=3 pagerItems=1`： 当前页切片只在 .Paginator.Pages ，... |
| `public PageContext WithDates(DateTimeOffset date, DateTimeOffset? lastMod)` | method | 共享浅拷贝实现：仅 Permalink/RelPermalink/Pages/Paginator 可变 |

### `PaginatorGroupBoundary` (record struct)

分组分页的**边界**：组键 + 该组项目数（按扁平化顺序）

| 成员 | 种类 | 说明 |
|---|---|---|
| `(string Key, int Count)` | primary ctor |  |

### `PaginatorPageGroup` (record)

分组分页的**一组**：组键 + 该组在当前页里的页面

| 成员 | 种类 | 说明 |
|---|---|---|
| `(string Key, IReadOnlyList<PageContext> Pages)` | primary ctor |  |

### `PaginatorView` (class)

分页视图（C1）：一个列表页被切成 N 个 pager 时，某一页的绑定数据。 对齐 Hugo Pager 字段子集（Pages/PageNumber/TotalPages/PagerSize/URL/ NumberOfElements/TotalNumberOfElements/HasPrev/HasNext/Prev/Next/First/Last/Pagers）。 由构建器逐页构造，渲染器转成模板对象（AOT 安全，无反射）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required IReadOnlyList<PageContext> AllItems` | property | 全量页面集合（各 pager 的 Pages 由它按页切片） |
| `public required int PageNumber` | property | 当前页码（从 1 开始） |
| `public required int PageSize` | property | 每页大小 |
| `public required string BaseRelPermalink` | property | 列表页基准 URL（以 / 结尾，如 /posts/） |
| `public required string PaginatePath` | property | 分页路径段（对齐 Hugo paginatePath，默认 page） |
| `public IReadOnlyList<PaginatorGroupBoundary>? GroupBoundaries` | property | **分组边界**（Hugo 的 .Paginate (.Pages.GroupByDate "2006") 形态）： 分组键 + 该组的项目数，按扁平化顺序排列。分页切的是**底层页面**， 而 .PageGroups 要把当前页的切片**按原分组重新切分**。 探针（Hugo v0.166，5 篇文章跨 2 年、pagerSize=2）： TotalNumberOfElements =5、 TotalPages =3、第 1 页 PageGroups = [2025:2] 、 第 2 页 = [2025:1][2024:1] （跨组的页会同时出现两个组） |
| `public IReadOnlyList<PaginatorPageGroup> PageGroups` | property | 当前页的**分组视图**（无分组边界时为空，对齐 Hugo：非分组分页的 PageGroups 为空） |
| `public IReadOnlyList<PageContext> Pages` | property | 当前页的项目切片 |
| `public int TotalItems` | property | 总项目数 |
| `public int TotalPages` | property | 总页数（空集合恒 1，对齐 Hugo：空列表也有一页） |
| `public int NumberOfElements` | property | 当前页项目数 |
| `public bool HasPrev` | property | 是否有上一页 |
| `public bool HasNext` | property | 是否有下一页 |
| `public bool IsFirst` | property | 是否首页 |
| `public bool IsLast` | property | 是否末页 |
| `public IReadOnlyList<PageContext> Slice(int pageNumber)` | method | 指定页码的切片（页码越界时钳制到有效区间） |
| `public string UrlForPage(int pageNumber)` | method | 指定页码的 URL（首页 = 基准 URL，第 N 页 = {基准}{paginatePath}/{N}/） |
| `public string URL` | property | 当前页 URL |
| `public PaginatorView ForPage(int pageNumber)` | method | 指定页码的分页视图（共享 AllItems，切片按需） |
| `public PaginatorView WithGroupBoundaries(IReadOnlyList<PaginatorGroupBoundary> boundaries)` | method | 带分组边界的副本（`.Paginate` 传入分组集合时用） |
| `public PaginatorView First` | property | 首页 pager（对齐 Hugo .Paginator.First） |
| `public PaginatorView Last` | property | 末页 pager |
| `public PaginatorView? Prev` | property | 上一页 pager（无则 null） |
| `public PaginatorView? Next` | property | 下一页 pager（无则 null） |
| `public IReadOnlyList<PaginatorView> Pagers` | property | 全部分页视图（对齐 Hugo .Paginator.Pagers） |
| `public static PaginatorView Create(IReadOnlyList<PageContext> allItems, int pageNumber, int pageSize, string baseRelPermalink, string paginatePath)` | method | 构造分页视图：pageSize &lt; 1 视为 1（防御除零），页码钳制到 [1, TotalPages] |

### `SassOptions` (class)

Sass 编译选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public SassOutputStyle OutputStyle` | property | 输出样式 |
| `public bool GenerateSourceMap` | property | 是否生成 Source Map |
| `public IReadOnlyList<string> IncludePaths` | property | 包含路径 |
| `public bool Minify` | property | 是否压缩输出 |

### `SassOutputStyle` (enum)

Sass 输出样式

| 成员 | 种类 | 说明 |
|---|---|---|
| `Expanded` | enum value | 展开格式 |
| `Compressed` | enum value | 压缩格式 |

### `ShortcodeContext` (record struct)

短代码上下文

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Name` | property | 短代码名称 |
| `public required IReadOnlyDictionary<string, string> Parameters` | property | 短代码参数 |
| `public required IReadOnlyList<string> PositionalArgs` | property | 位置参数 |
| `public string? InnerContent` | property | 内部内容（对于配对短代码） |
| `public object? Page` | property | 当前页面上下文 |
| `public object? Site` | property | 站点上下文 |
| `public ShortcodeParent? Parent` | property | 父短代码上下文（Hugo 的 .Parent ；顶层短代码为 null）。 成对短代码的"容器/成员"结构靠它判断：Narrow 的 tab.html 首行即 {{ if not .Parent }}{{ errorf "必须嵌套在 tabs 内" }}{{ end }} |
| `public int Ordinal` | property | 同级序号（Hugo 的 .Ordinal ，0 起）。Hugo 语义是"相对父级的序号"， 顶层短代码即它在页面内容中的出现次序；tab.html 用它拼 panel id （ printf "%s-panel-%d" (printf "tabs-%d" .Parent.Ordinal) .Ordinal ） |
| `public bool IsSelfClosing` | property | 是否为自闭合短代码 |

### `ShortcodeParent` (record)

父短代码链上的一个节点（Hugo .Parent 的模板视角）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `(string Name, int Ordinal, IReadOnlyDictionary<string, string> Parameters, IReadOnlyList<string> PositionalArgs, string? InnerContent, ShortcodeParent? Parent)` | primary ctor |  |

### `SiteContext` (class)

站点上下文

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Title` | property | 站点标题 |
| `public required string BaseURL` | property | 基础 URL |
| `public required string Language` | property | 语言代码 |
| `public required IReadOnlyList<PageContext> Pages` | property | 所有页面 |
| `public required IReadOnlyList<PageContext> RegularPages` | property | 常规页面（不含列表页） |
| `public required TaxonomyCollection Taxonomies` | property | 分类系统 |
| `public required MenuCollection Menus` | property | 菜单集合 |
| `public required SiteConfig Config` | property | 站点配置 |
| `public IReadOnlyDictionary<string, object> Data` | property | 数据文件 |
| `public IReadOnlyDictionary<string, object> Params` | property | 站点参数 |
| `public DateTimeOffset BuildDate` | property | 构建时间 |
| `public DateTimeOffset? LastChange` | property | 最后修改时间 |
| `public bool IsMultiLingual` | property | 是否为多语言站点 |
| `public IReadOnlyList<string> Languages` | property | 可用语言列表 |
| `public IReadOnlyDictionary<string, string> Translations` | property | i18n 翻译表（站点覆盖主题，键为翻译 ID）； i18n 模板函数消费，缺键返回空串（对齐 Hugo）。 多语言站点（0.4.0）：此处为**默认语言**的表（既有消费方兼容）， 按页面语言取表见 TranslationsByLanguage |
| `public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> TranslationsByLanguage` | property | 各语言的 i18n 翻译表（0.4.0 多语言）：语言码 → 该语言表（含主题回退 与 zh-cn→zh 主段回退链，语义同 Translations 的单语言版）。 单语言站点为空字典（i18n 消费方回落 Translations） |
| `public IReadOnlyList<PageContext> PaginatorPages` | property | 站点级分页回落值（首页切片）：列表页未逐页绑定分页器时（如非列表页或 分页关闭）模板 site.paginator / 全局 paginator 的取值。 分页多页产出见 PageContext.Paginator 的逐页绑定 |
| `public int PaginatorTotalPages` | property | 站点级分页总页数（回落值；分页渲染以 PageContext.Paginator 为准） |
| `public int PaginatorPageNumber` | property | 站点级分页页码（回落值，恒 1；分页渲染以 PageContext.Paginator 为准） |

### `TaxonomyCollection` (class)

分类系统集合

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required IReadOnlyDictionary<string, IReadOnlyList<TaxonomyTerm>> Taxonomies` | property | 分类字典 |

### `TaxonomyTerm` (class)

分类术语

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Name` | property | 术语名称 |
| `public required string Slug` | property | URL 友好的名称 |
| `public required IReadOnlyList<PageContext> Pages` | property | 关联的页面列表 |
| `public int Count` | property | 页面数量 |
| `public string? Permalink` | property | 永久链接 |

### `TemplateContext` (class)

模板上下文

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required PageContext Page` | property | 页面上下文 |
| `public required SiteContext Site` | property | 站点上下文 |
| `public IReadOnlyDictionary<string, object> Params` | property | 自定义参数 |
| `public IReadOnlyDictionary<string, object> Data` | property | 数据文件内容 |
| `public string? Language` | property | 当前语言 |
| `public bool IsHome` | property | 是否为首页 |
| `public bool IsList` | property | 是否为列表页 |
| `public bool IsSingle` | property | 是否为单页 |
| `public IReadOnlyList<PageContext>? Pages` | property | 当前页面集合（Hugo .Pages 语义）：term 页为该词条的页面列表； null 时模板变量 pages 回落为全站 regular_pages（旧行为） |
| `public IReadOnlySet<string>? RenderedDependencies` | property | 渲染期依赖收集结果（T4.1）：渲染完成后由渲染器填充—— 实际 include 的模板物理路径与 data:site.* 数据访问键 |
| `public IReadOnlyDictionary<string, object?>? ExtraValues` | property | 附加模型值（短代码/render hook 的**内联变量表**，FLUID-MIGRATION-PLAN P5-4/P5-5）：渲染器把它们合并进模板模型的顶层键——Fluid 路径合并进 Fluid 上下文模型（短代码的 params/inner/name、render hook 的 destination/text/level 等），Scriban 路径的等价物是 PushGlobal。 页面渲染不使用（标准 page/site/params 模型足够） |

### `TranslationLink` (class)

翻译副本链接（对齐 Hugo .Page.Translations 的元素形态： 语言码、语言显示名、该语言副本的绝对链接）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Language` | property | 语言码（[languages] 配置键，如 zh-cn） |
| `public string LanguageName` | property | 语言显示名（[languages.xx] 的 languageName） |
| `public required string Permalink` | property | 该语言副本的绝对 URL |

### `ValidationError` (record struct)

验证错误

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string PropertyPath` | property | 属性路径 |
| `public required string Message` | property | 错误消息 |
| `public string? ErrorCode` | property | 错误代码 |
| `public string? ExpectedValue` | property | 期望值 |
| `public string? ActualValue` | property | 实际值 |

### `ValidationResult` (record struct)

验证结果

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required bool IsValid` | property | 是否有效 |
| `public required IReadOnlyList<ValidationError> Errors` | property | 验证错误列表 |
| `public static ValidationResult Success` | property | 创建成功的验证结果 |
| `public static ValidationResult Failure(params ValidationError[] errors)` | method | 创建失败的验证结果 |

## Flint.Core.Assets

### `AssetIndexEntry` (record)

单条资产索引条目（路径均为相对路径，跨机器/checkout 可移植）

| 成员 | 种类 | 说明 |
|---|---|---|
| `(long SourceMtimeTicks, long SourceSize, string SourceHash, string OutputRelative, string? OutputHash, long OutputMtimeTicks, int OutputSize)` | primary ctor |  |

### `AssetIndexStore` (class)

资产索引（单 blob，全量重写；条目 = 源相对路径 + 源 mtime/size + 产物信息）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public int Count` | property | 加载的条目数（诊断/测试用） |
| `public AssetIndexStore(ulong siteHash)` | ctor | 创建空索引 |
| `public static AssetIndexStore Load(string blobPath, ulong siteHash)` | method | 从 blob 加载索引；文件不存在/魔数不符/站点标识不符/损坏时返回空索引 （缓存永远不阻断构建） |
| `public bool TryGet(string sourceRelativePath, out AssetIndexEntry entry)` | method | 按源相对路径查条目 |
| `public void Set(string sourceRelativePath, AssetIndexEntry entry)` | method | 写入/覆盖条目 |
| `public void Save(string blobPath)` | method | 全量重写 blob（原子：临时文件 + 替换）。索引体积为每资产 ~150 字节， 千级资产几百 KB，全量重写成本可忽略 |

### `AssetPipeline` (class : IAssetPipeline)

资源处理管道实现 整合图像处理、Sass 编译、JavaScript 打包等资源处理器 支持并行处理和缓存

| 成员 | 种类 | 说明 |
|---|---|---|
| `public AssetPipeline(AssetPipelineOptions? options = null, IImageProcessor? imageProcessor = null, ISassCompiler? sassCompiler = null, IJavaScriptBundler? jsBundler = null, IContentAddressableCache? cache = null)` | ctor | 创建资源管道 |
| `public async ValueTask<ProcessedAsset> ProcessAsync(AssetFile asset, CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask<IReadOnlyList<ProcessedAsset>> ProcessBatchAsync(IReadOnlyList<AssetFile> assets, CancellationToken cancellationToken = default)` | method |  |
| `public async IAsyncEnumerable<ProcessedAsset> ProcessStreamAsync(IAsyncEnumerable<AssetFile> assets, [EnumeratorCancellation] CancellationToken cancellationToken = default)` | method |  |
| `public void ClearMemoryCache()` | method | 清除内存缓存 |
| `public int MemoryCacheCount` | property | 获取内存缓存统计 |

### `AssetPipelineOptions` (class)

资源管道配置选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public int MaxParallelism` | property | 最大并行度 |
| `public bool EnableMemoryCache` | property | 是否启用内存缓存 |
| `public bool EnablePersistentCache` | property | 是否启用持久化缓存 |
| `public bool ProcessImages` | property | 是否处理图像 |
| `public bool CompileSass` | property | 是否编译 Sass |
| `public bool ProcessScripts` | property | 是否处理脚本 |
| `public bool MinifyCss` | property | 是否压缩 CSS |
| `public bool FailOnProcessingError` | property | 处理错误时是否抛出异常 |
| `public string SourceDirectory` | property | 源目录 |
| `public string OutputDirectory` | property | 输出目录 |
| `public ImageProcessingOptions DefaultImageOptions` | property | 默认图像处理选项 |
| `public SassOptions DefaultSassOptions` | property | 默认 Sass 编译选项 |
| `public BundleOptions DefaultBundleOptions` | property | 默认 JavaScript 打包选项 |

### `CssMinifier` (class)

CSS 压缩器。Lightning CSS 不可用时回退简单压缩，避免强依赖外部 CLI。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static string Minify(string css)` | method | 压缩 CSS；外部 CLI 失败时抛异常，由调用方按 FailOnProcessingError 处理。 |

### `DiskAssetCache` (class : IContentAddressableCache)

磁盘资源缓存 以"内容哈希 + 选项指纹"为键（键由 AssetPipeline 组成），产物落盘跨进程复用； 目录布局： cacheDir/aa/&lt;key&gt;.json （元数据）+ cacheDir/aa/&lt;key&gt;.bin （内容字节）。 参考 Hugo filecache 的命名缓存 + MaxAge + pruner 设计。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public DiskAssetCache(string cacheDir, TimeSpan? maxAge = null)` | ctor | 创建磁盘资源缓存 |
| `public static string DefaultCacheDirectory` | property | 默认缓存目录（跨站点共享，对齐 Hugo 的用户级 filecache 位置） |
| `public async ValueTask<T?> GetAsync<T>(string contentHash, CancellationToken cancellationToken = default) where T : class` | method |  |
| `public async ValueTask SetAsync<T>(string contentHash, T value, CancellationToken cancellationToken = default) where T : class` | method |  |
| `public ValueTask<bool> ContainsAsync(string contentHash, CancellationToken cancellationToken = default)` | method |  |
| `public ValueTask<bool> RemoveAsync(string contentHash, CancellationToken cancellationToken = default)` | method |  |
| `public ValueTask ClearAsync(CancellationToken cancellationToken = default)` | method |  |
| `public CacheStatistics GetStatistics()` | method |  |
| `public int Prune()` | method | 清理超过 MaxAge 的过期条目（对齐 Hugo 的 filecache pruner），返回删除的条目数 |

### `ImageProcessor` (class : IImageProcessor)

图像处理器实现 支持图像缩放、裁剪、旋转、格式转换和响应式图像生成

| 成员 | 种类 | 说明 |
|---|---|---|
| `public ValueTask<ProcessedAsset> ProcessAsync(AssetFile image, ImageProcessingOptions options, CancellationToken cancellationToken = default)` | method | 处理图像 |
| `public async ValueTask<IReadOnlyList<ProcessedAsset>> GenerateResponsiveAsync(AssetFile image, int[] widths, CancellationToken cancellationToken = default)` | method | 生成响应式图像 |
| `public CoreImageInfo GetImageInfo(AssetFile image)` | method | 获取图像信息 |

### `JavaScriptBundleException` (class : Exception)

JavaScript 打包异常

| 成员 | 种类 | 说明 |
|---|---|---|
| `public JavaScriptBundleException(string message) : base(message)` | ctor |  |
| `public JavaScriptBundleException(string message, Exception innerException) : base(message, innerException)` | ctor |  |

### `JavaScriptBundler` (class : IJavaScriptBundler)

JavaScript 打包器实现 使用 esbuild 进行 JavaScript 打包、转译和压缩

| 成员 | 种类 | 说明 |
|---|---|---|
| `public async ValueTask<ProcessedAsset> BundleAsync(IReadOnlyList<AssetFile> scripts, BundleOptions options, CancellationToken cancellationToken = default)` | method | 打包多个 JavaScript 文件 |
| `public async ValueTask<ProcessedAsset> TranspileAsync(AssetFile script, BundleOptions options, CancellationToken cancellationToken = default)` | method | 转译单个 JavaScript 文件 |

### `SassCompilationException` (class : Exception)

Dart Sass 编译失败。携带源文件路径与 CLI stderr 明细。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public SassCompilationException(string message, string? sourcePath = null, string? details = null, Exception? innerException = null) : base(message, innerException)` | ctor |  |
| `public string? SourcePath` | property | 编译失败的源文件路径 |
| `public string? Details` | property | Dart Sass CLI 的 stderr 原文 |

### `SassCompiler` (class : ISassCompiler, IDisposable)

Sass/SCSS 编译器实现 统一调用外部 Dart Sass CLI（FLINT_SASS / PATH / 发布目录）， 支持 .sass 与 .scss、压缩输出与内联 source map。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public async ValueTask<ProcessedAsset> CompileAsync(AssetFile sassFile, SassOptions options, CancellationToken cancellationToken = default)` | method |  |
| `public void Dispose()` | method |  |

## Flint.Core.Configuration

### `AuthorConfig` (class)

作者配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Name` | property | 作者名称 |
| `public string? Email` | property | 作者邮箱 |
| `public string? URL` | property | 作者网站 |

### `CacheConfig` (class)

缓存配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool Enabled` | property | 是否启用缓存 |
| `public string? Dir` | property | 缓存目录 |
| `public int MaxSize` | property | 最大缓存大小（MB） |

### `ConfigFormat` (enum)

配置格式

| 成员 | 种类 | 说明 |
|---|---|---|
| `Toml` | enum value | TOML 格式 |
| `Yaml` | enum value | YAML 格式 |
| `Json` | enum value | JSON 格式 |

### `ConfigLoader` (class : IConfigLoader)

配置加载器实现 支持自动检测配置文件格式

| 成员 | 种类 | 说明 |
|---|---|---|
| `public async ValueTask<SiteConfig> LoadAsync(string configPath, CancellationToken cancellationToken = default)` | method |  |
| `public SiteConfig Load(string configPath)` | method |  |
| `public async ValueTask<SiteConfig> AutoLoadAsync(string directory, CancellationToken cancellationToken = default)` | method |  |
| `public static SiteConfig? TryLoadConfigDirectory(string directory)` | method |  |
| `public async ValueTask SaveAsync(SiteConfig config, string configPath, ConfigFormat format = ConfigFormat.Toml, CancellationToken cancellationToken = default)` | method |  |
| `public static string? FindConfigFile(string directory)` | method | 在目录中查找配置文件 |
| `public static string? TryGetThemeName(string siteDir)` | method | 读取站点配置的 theme 名（主题 archetype/资源回退判定用）。 已知边界：TOML 兼容层只解析 TOML 形态配置，YAML/JSON 配置的站点返回 null |
| `public static bool HasConfigFile(string directory)` | method | 检查目录是否包含配置文件 |
| `public static SiteConfig GetDefaultConfig(string baseUrl = "http://localhost:1313/", string title = "My Site")` | method | 获取默认配置 |

### `ConfigNormalizer` (class)

配置树归一化器 将 TOML/JSON 解析产物统一为 Dictionary&lt;string, object&gt; 字典树 （嵌套表 → 字典、数组 → List&lt;object&gt;、TomlDateTime → DateTimeOffset、键保留原样）， 使 ConfigParser 只需一份字典映射（对齐 Hugo 的 map 合并层 + 单份解码思路）。 GetDict* 辅助同时兼容 camelCase 与全小写键，故此处不强制小写化。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static Dictionary<string, object> NormalizeToml(TomlTable table)` | method | 将 Tommy 解析模型归一化为字典树 |
| `public static Dictionary<string, object> NormalizeJson(System.Text.Json.JsonElement element)` | method | 将 System.Text.Json 元素归一化为字典树 |

### `ConfigParser` (class)

配置解析器 - 支持 TOML、YAML、JSON 三种格式 提供解析和序列化功能，确保往返一致性

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static ConfigFormat DetectFormat(string filePath)` | method | 检测配置文件格式 |
| `public static SiteConfig Parse(string content, ConfigFormat format)` | method | 根据格式解析配置内容 |
| `public static string Serialize(SiteConfig config, ConfigFormat format)` | method | 根据格式序列化配置 |
| `public static SiteConfig ParseToml(string content)` | method | 解析 TOML 配置 |
| `public static SiteConfig ParseMergedTomlDict(Dictionary<string, object> merged)` | method | 从**已合并**的 TOML 字典构造站点配置。 供 config/_default/ 目录式配置（Hugo 0.116+ 推荐形式）使用： 各文件先合并为单一字典，再走统一的归一化与模型转换路径 |
| `public static Dictionary<string, object> ParseTomlDict(string content)` | method | 解析单个配置文件为**原始字典**（不做模型转换），供目录式配置按段合并 |
| `public static Dictionary<string, object> ParseYamlDict(string content)` | method | 解析单个 YAML 配置文件为原始字典（供目录式配置按段合并） |
| `public static string SerializeToml(SiteConfig config)` | method | 序列化为 TOML 格式 |
| `public static SiteConfig ParseYaml(string content)` | method | 解析 YAML 配置 |
| `public static string SerializeYaml(SiteConfig config)` | method | 序列化为 YAML 格式 |
| `public static SiteConfig ParseJson(string content)` | method | 解析 JSON 配置 |
| `public static string SerializeJson(SiteConfig config)` | method | 序列化为 JSON 格式（source-gen，无反射——对齐项目内既有 source-gen 序列化模式） |

### `ConfigValidator` (class : IConfigValidator)

配置验证器 - 验证站点配置的有效性

| 成员 | 种类 | 说明 |
|---|---|---|
| `public ValidationResult Validate(SiteConfig config)` | method |  |

### `EnvironmentOverrides` (class)

环境变量覆盖处理器 支持通过环境变量覆盖配置文件中的值

| 成员 | 种类 | 说明 |
|---|---|---|
| `public const string Prefix = "Flint_"` | field | 环境变量前缀 |
| `public const string Separator = "__"` | field | 嵌套属性分隔符 |
| `public static SiteConfig ApplyOverrides(SiteConfig config)` | method | 应用环境变量覆盖到配置 |

### `GoldmarkConfig` (class)

Goldmark 配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool Unsafe` | property | 是否启用不安全 HTML |
| `public GoldmarkExtensions Extensions` | property | 扩展配置 |

### `GoldmarkExtensions` (class)

Goldmark 扩展配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool Table` | property | 是否启用表格 |
| `public bool Strikethrough` | property | 是否启用删除线 |
| `public bool TaskList` | property | 是否启用任务列表 |
| `public bool Footnote` | property | 是否启用脚注 |
| `public bool DefinitionList` | property | 是否启用定义列表 |
| `public bool Typographer` | property | 是否启用排版替换 |

### `HighlightConfig` (class)

代码高亮配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string Style` | property | 高亮样式 |
| `public bool LineNos` | property | 是否显示行号 |
| `public bool LineNumbersInTable` | property | 行号是否在表格中 |
| `public int TabWidth` | property | Tab 宽度 |

### `LanguageConfig` (class)

语言配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string LanguageName` | property | 语言名称 |
| `public int Weight` | property | 语言权重 |
| `public string? Title` | property | 站点标题 |
| `public string? ContentDir` | property | 内容目录 |
| `public IReadOnlyDictionary<string, object> Params` | property | 语言参数 |

### `MarkupConfig` (class)

Markdown 渲染配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public TableOfContentsConfig TableOfContents` | property | 目录配置 |
| `public HighlightConfig Highlight` | property | 代码高亮配置 |
| `public GoldmarkConfig Goldmark` | property | Goldmark 配置 |

### `MenuConfig` (class)

菜单配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public IReadOnlyDictionary<string, IReadOnlyList<MenuItemConfig>> Menus` | property | 菜单定义 |

### `MenuItemConfig` (record)

菜单项配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Name` | property | 菜单项名称 |
| `public string? URL` | property | 菜单项 URL |
| `public int Weight` | property | 菜单项权重 |
| `public string? Identifier` | property | 菜单项标识 |
| `public string? Parent` | property | 父菜单项标识 |
| `public bool FromPage` | property | 是否来自页面 front matter（Hugo 的 MenuEntry.Page 非 nil 场景）： config 定义的菜单项无对应页面，hasMenuCurrent/IsMenuCurrent 对它们 恒为 false（Hugo 语义，techdoc/loveit/stack 实测） |
| `public string? Pre` | property | 前置内容 |
| `public string? Post` | property | 后置内容 |

### `ModuleConfig` (class)

模块配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public IReadOnlyList<ModuleImport> Imports` | property | 模块导入 |

### `ModuleImport` (class)

模块导入

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Path` | property | 模块路径 |
| `public bool Disabled` | property | 是否禁用 |
| `public IReadOnlyList<ModuleMount> Mounts` | property | 挂载点 |

### `ModuleMount` (class)

模块挂载点

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Source` | property | 源路径 |
| `public required string Target` | property | 目标路径 |

### `OutputConfig` (class)

输出配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public IReadOnlyList<string> Home` | property | 首页输出格式 |
| `public IReadOnlyList<string> Section` | property | 章节输出格式 |
| `public IReadOnlyList<string> Taxonomy` | property | 分类输出格式 |
| `public IReadOnlyList<string> Term` | property | 术语输出格式 |
| `public IReadOnlyList<string> Page` | property | 页面输出格式 |

### `PermalinkConfig` (class)

永久链接配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string Posts` | property | 文章永久链接模式。对齐 Hugo 现代语义（用户裁决 2026-09-08）： 未配置（空串）时 URL = content 相对路径的目录结构（/posts/page-1/）； 显式配置 pattern 才展开 token |
| `public string Pages` | property | 页面永久链接模式。语义同 Posts：空串 = 目录结构 |
| `public string Categories` | property | 分类永久链接模式 |
| `public string Tags` | property | 标签永久链接模式 |

### `SecurityConfig` (class)

安全配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public IReadOnlyList<string> AllowedDomains` | property | 允许的 HTTP 域名 |
| `public IReadOnlyList<string> AllowedCommands` | property | 允许的命令 |
| `public int HttpTimeout` | property | HTTP 请求超时（秒） |
| `public bool AutoEscapeTemplates` | property | 模板严格转义开关（Flint 扩展，默认 false ）： [security] autoEscapeTemplates = true 。 开启后 safe* 过滤器返回的 Templates.SafeString 原样输出， 其余字符串按 HTML 实体转义。引擎拼接点（属性位）的编码不受此开关影响、恒常生效。 注意：当前两个模板引擎都没有 Go html/template 的上下文分析能力，整站严格转义 会造成 .Content/inner 二次转义——默认关，仅供内容全部由数据的站点试用 |

### `SiteConfig` (class)

站点配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string BaseURL` | property | 基础 URL |
| `public required string Title` | property | 站点标题 |
| `public string LanguageCode` | property | 语言代码 |
| `public string Theme` | property | 主题名称（多主题以逗号分隔，前面的优先——对齐 Hugo theme 数组语义） |
| `public IReadOnlyList<string> ThemeNames` | property | 主题名列表（Theme 按逗号拆分，保序，前面的优先）； 模板/资源/参数/archetypes 的主题回退链统一消费此列表 |
| `public string Engine` | property | 模板引擎策略（FLUID-MIGRATION-PLAN P0-3）：配置键 engine ， 取值 auto（默认，双轨路由）/ fluid（全站 Fluid）/ scriban（全站 Scriban）。 未配置或无法识别时按 auto 处理——现有 Hugo 主题站点行为不变 |
| `public bool DisableShortcodes` | property | 关闭短代码（FLUID-MIGRATION-PLAN P5-3）：true 时连内置 C# 短代码 （figure/highlight/ref 等）也不注册，内容管线完全不经短代码—— Fluid 主力站点的零短代码形态。缺省 false |
| `public bool BuildDrafts` | property | 是否构建草稿 |
| `public bool BuildFuture` | property | 是否构建未来内容 |
| `public bool BuildExpired` | property | 是否构建过期内容 |
| `public int Paginate` | property | 每页文章数 |
| `public string PaginatePath` | property | 分页路径 |
| `public PermalinkConfig Permalinks` | property | 永久链接配置 |
| `public TaxonomyConfig Taxonomies` | property | 分类配置 |
| `public MenuConfig Menus` | property | 菜单配置 |
| `public IReadOnlyDictionary<string, object> Params` | property | 站点参数 |
| `public MarkupConfig Markup` | property | Markdown 渲染配置 |
| `public OutputConfig Outputs` | property | 输出格式配置 |
| `public IReadOnlyDictionary<string, LanguageConfig> Languages` | property | 多语言配置 |
| `public ModuleConfig Module` | property | 模块配置 |
| `public SecurityConfig Security` | property | 安全配置 |
| `public CacheConfig Caches` | property | 缓存配置 |
| `public bool BuildCache` | property | 构建缓存开关（Flint 扩展，2026-12-09 默认开启）： [build] cache = false 关闭持久内容缓存与输出写盘跳过（内容 blob、output.blob 全部不读写） |
| `public bool OptimizeStaticImages` | property | static/ 图片处理开关（Flint 扩展，默认 false ）：static 默认原样拷贝 （对齐 Hugo）； [build] optimizeStaticImages = true 恢复"解码重编码"旧行为 |
| `public bool EnableGitInfo` | property | 是否启用 Git 信息（Hugo enableGitInfo ）：启用后页面可用 :git 特殊日期源 |
| `public bool EnableInlineShortcodes` | property | 是否启用内联短代码（Hugo enableInlineShortcodes ）：启用后内容里 {{&lt; name.inline &gt;}}…{{&lt; /name.inline &gt;}} 的成对标签作为 "内容内定义的模板"原位渲染（主题示例内容常用；见 InlineShortcode ） |
| `public string TimeZone` | property | 站点时区（IANA 名称，Hugo timeZone ）： 无偏移的日期值按此时区解释；空串时沿用本机时区 |
| `public int SummaryLength` | property | 摘要长度 |
| `public string? Copyright` | property | 版权信息 |
| `public AuthorConfig? Author` | property | 作者信息 |
| `public bool DisablePathToLower` | property | 是否禁用路径小写转换 |
| `public IReadOnlyList<string> DisableKinds` | property | 禁用的 Kind/输出类型列表（对齐 Hugo 语义，如 ["RSS", "sitemap"]；空 = 全部启用） |
| `public string ContentDir` | property | 内容目录 |
| `public string LayoutDir` | property | 布局目录 |
| `public string StaticDir` | property | 静态文件目录 |
| `public string AssetDir` | property | 资源目录 |
| `public string DataDir` | property | 数据目录 |
| `public string PublishDir` | property | 发布目录 |
| `public string ArchetypeDir` | property | 原型目录 |

### `TableOfContentsConfig` (class)

目录配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public int StartLevel` | property | 起始标题级别 |
| `public int EndLevel` | property | 结束标题级别 |
| `public bool Ordered` | property | 是否有序列表 |

### `TaxonomyConfig` (class)

分类配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool Declared` | property | 站点配置里**显式声明**过 [taxonomies] （Hugo 语义：声明即**替换**默认 tags/categories，故需要与"缺省用默认"区分开——主题级 [taxonomies] 的 合并也依赖该标志：站点没声明时才采用主题的） |
| `public IReadOnlyDictionary<string, string> Taxonomies` | property | 分类名称映射（键=单数名、值=复数名） |

### `ThemeParamsMerger` (class)

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static SiteConfig Merge(SiteConfig config, string sourcePath)` | method | 主题默认 params 合并进站点（config/_default/params.* 优先于 theme.toml 的 [params]）； 主题未安装/无 params/解析失败时返回原 config（合并是尽力而为，不阻断构建） |

### `TomlArray` (class : List<object?>)

TOML 数组：普通数组。

### `TomlException` (class : Exception)

TOML 解析失败。替代原 TomlException，保留 catch 语义。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public TomlException(string message) : base(message)` | ctor |  |
| `public TomlException(string message, Exception innerException) : base(message, innerException)` | ctor |  |

### `TomlTable` (class : Dictionary<string, object?>)

TOML 表：键值对，值可以是标量、TomlTable、TomlArray、TomlTableArray。

### `TomlTableArray` (class : List<TomlTable>)

TOML 表数组：[[key]] 形态。

### `Translations` (class)

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static IReadOnlyDictionary<string, string> Load(string sourcePath, IReadOnlyList<string>? themeNames, string? language)` | method | 加载语言翻译表：主题 i18n 先入、站点 i18n 覆盖（先入者胜的反向——主题先注册、 站点后注册覆盖）。回退链：精确语言码 → 语言主段（zh-cn → zh）→ 空表 |

## Flint.Core.Content

### `ContentCacheStore` (class)

持久内容缓存（单 blob，追加式记录流；条目 = 相对路径 + mtime + 原始字节）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public ContentCacheStore(string? magic = null)` | ctor | 创建空缓存（无参 = 内容 blob 魔数；输出索引传入独立魔数） |
| `public int Count` | property | 加载的条目数（诊断/测试用） |
| `public int HitCount` | property | 本次构建是否命中过缓存（诊断用） |
| `public int MissCount` | property | 本次构建需要重读的条目数（诊断用） |
| `public static ContentCacheStore Load(string blobPath, string? magic = null)` | method | 从 blob 文件加载缓存；文件不存在/格式不符/损坏时静默返回空缓存 （缓存永远不阻断构建——首次构建、清理后、格式升级均落到这条路径） |
| `public bool TryGet(string relativePath, long mtimeTicks, int size, out ReadOnlyMemory<byte> content)` | method | 命中查询：键 = （相对路径, mtime, size）三者全等才命中； 内容以 ReadOnlyMemory{T} 切片返回（引用加载缓冲区或追加缓冲，零拷贝） |
| `public bool TryGetByPath(string relativePath, out ReadOnlyMemory<byte> content)` | method | 仅按路径命中（输出写盘跳过用）：输出产物的键是路径 + 内容哈希 （哈希即 payload），无 mtime/size 语义——写入时两字段填 0 |
| `public bool TryGetEntry(string relativePath, out (long MtimeTicks, ReadOnlyMemory<byte> Content) entry)` | method | 按路径取存档条目（含内容与 mtime；B5.7 条目集缩小全量重写用）： 与 TryGetByPath 的区别是同时给出元数据，不参与命中统计 |
| `public void AppendOrCompact(string blobPath, IEnumerable<(string RelPath, long MtimeTicks, ReadOnlyMemory<byte> Content)> entries)` | method | 条目级写入（B5.7/D40）：未命中条目追加到 blob 末尾；当现存文件大小 超过活跃内容两倍时整体重写压缩。首次构建（文件不存在/为空）直接全量写。 任何错误由调用方转 CACHE001 告警 |
| `public void Save(string blobPath, IEnumerable<(string RelPath, long MtimeTicks, ReadOnlyMemory<byte> Content)> entries)` | method | 全量重写 blob（原子：临时文件 + 替换）。压缩与输出索引写盘用； 条目内容可能来自加载缓冲或追加缓冲，重写后统一落到新文件 |

### `ContentHashCache` (class)

内容哈希缓存（内存版，随构建器生命周期） 用于跳过未变化的文件，加速增量构建

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool TryGetCached(ContentFile file, out ParsedContent? cached)` | method | 尝试从缓存获取已解析的内容 |
| `public void Set(ContentFile file, ParsedContent content)` | method | 添加或更新缓存 |
| `public void Clear()` | method | 清除缓存 |
| `public int Count` | property | 获取缓存条目数 |

### `ContentHasher` (class)

内容哈希计算器

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static string ComputeHash(ReadOnlySpan<byte> content)` | method | 计算字节内容的 SHA256 哈希 |
| `public static string ComputeHash(ReadOnlySpan<char> content)` | method | 计算字符串内容的 SHA256 哈希 |
| `public static string ComputeHash(string content)` | method | 计算字符串内容的 SHA256 哈希 |
| `public static string ComputeSriHash(ReadOnlySpan<byte> content)` | method | 计算 SRI（子资源完整性）哈希 |
| `public static string ComputeShortHash(ReadOnlySpan<byte> content, int length = 8)` | method | 计算短哈希（用于文件名指纹） |
| `public static string GenerateFingerprintedPath(string originalPath, ReadOnlySpan<byte> content)` | method | 生成带指纹的文件名 |

### `ContentParser` (class : IContentParser)

内容解析器实现 整合 Front Matter、Markdown、短代码解析，构建 ParsedContent

| 成员 | 种类 | 说明 |
|---|---|---|
| `public TimeZoneInfo? SiteTimeZone` | property | 站点时区（Hugo timeZone 配置）：无偏移的日期值按此时区解释。 由站点装配点在构建前设置；null 时沿用本机时区 |
| `public IGitDateProvider? GitDates` | property | Hugo :git 特殊日期源的数据提供方。 由站点装配点在构建前设置；null 时 ":git" 源静默缺省 |
| `public ContentParser() : this(new FrontMatterParser(), new MarkdownParser(), new ShortcodeProcessor())` | ctor | 创建内容解析器实例（使用默认组件） |
| `public ContentParser(IFrontMatterParser frontMatterParser, IMarkdownParser markdownParser, ShortcodeProcessor shortcodeProcessor)` | ctor | 创建内容解析器实例（使用自定义组件） |
| `public ShortcodeProcessor ShortcodeProcessor` | property | 获取短代码处理器（用于注册自定义短代码） |
| `public async ValueTask<ParsedContent> ParseAsync(ContentFile file, CancellationToken cancellationToken = default)` | method |  |
| `public ParsedContent Parse(ContentFile file)` | method |  |
| `public async IAsyncEnumerable<ParsedContent> ParseBatchAsync(IEnumerable<ContentFile> files, [EnumeratorCancellation] CancellationToken cancellationToken = default)` | method |  |

### `ContentParserDateSetup` (class)

站点装配辅助：把 Hugo 日期处理链配置（ timeZone / enableGitInfo ）应用到内容解析器。 无效时区名 fail-fast（对齐 Hugo：timeZone 配置错误构建即失败），在装配点而非解析中途暴露。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static void Apply(ContentParser parser, Configuration.SiteConfig config, string contentDirectory)` | method |  |

### `FrontMatterParseException` (class : FormatException)

Front Matter 解析异常 当文档存在完整的 Front Matter 分隔符但内容格式错误时抛出， 用于区分"没有 Front Matter"（正常情况）与"Front Matter 格式错误"（应当让构建失败）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string Format` | property | Front Matter 格式（Yaml/Toml/Json） |
| `public int Line` | property | 错误所在行（1-based；无法定位时为 0） |
| `public int Column` | property | 错误所在列（1-based；无法定位时为 0） |
| `public FrontMatterParseException(string format, string message, Exception? innerException = null, int line = 0, int column = 0) : base(message, innerException)` | ctor | 创建 Front Matter 解析异常 |

### `FrontMatterParser` (class)

Front Matter 解析器——日期与时区语义部分 （主文件：FrontMatterParser.cs，含类声明与 DetectFormat 公开方法）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool TryParse(ReadOnlySpan<char> content, [NotNullWhen(true)] out FrontMatter? frontMatter, out ReadOnlySpan<char> remainingContent, TimeZoneInfo? siteTimeZone = null)` | method |  |
| `public (FrontMatter FrontMatter, string RemainingContent) Parse(string content, TimeZoneInfo? siteTimeZone = null)` | method |  |
| `public string Serialize(FrontMatter frontMatter, FrontMatterFormat format = FrontMatterFormat.Yaml)` | method |  |
| `public FrontMatterFormat DetectFormat(ReadOnlySpan<char> content)` | method |  |

### `GitDateProvider` (class : IGitDateProvider)

Hugo :git 日期源实现。 首次查询时对站点仓库执行一次 git log --format=%cI --name-only （log 从新到旧，每个路径首见行即其最后提交时间），构建 仓库相对路径 → committer date 的映射；后续查询 O(1)。 路径对齐：查询传入绝对路径，内部以仓库根换算为相对路径再查映射。 失败降级：非 git 仓库、git 不存在、命令失败——映射为空，查询恒返回 null。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public GitDateProvider(string contentDirectory)` | ctor |  |
| `public DateTimeOffset? GetLastCommitTime(string filePath)` | method |  |

### `HookedCodeBlockRenderer` (class : MarkdownObjectRenderer<HtmlRenderer, FencedCodeBlock>)

代码块的钩子渲染器（对齐 Hugo render-codeblock）： 语言专属钩子（render-codeblock-&lt;lang&gt;.html）优先于通用钩子（render-codeblock.html）； 两者皆缺时回退 Markdig 默认渲染。模板变量：identifier（语言）/inner（HTML 转义后 的代码文本）/attributes（恒空——Markdig 0.44 将 info string 的 key=value 部分 存于 internal 字段，公开 API 不可达）/ordinal/type

| 成员 | 种类 | 说明 |
|---|---|---|
| `public HookedCodeBlockRenderer(RenderHooks hooks)` | ctor |  |

### `HookedHeadingRenderer` (class : MarkdownObjectRenderer<HtmlRenderer, HeadingBlock>)

标题的钩子渲染器。id 取自动锚点扩展写入的 HtmlAttributes（可能为空）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public HookedHeadingRenderer(RenderHooks hooks)` | ctor |  |

### `HookedLinkRenderer` (class : MarkdownObjectRenderer<HtmlRenderer, LinkInline>)

链接与图片的钩子渲染器：图片优先走 render-image，其次 render-link （Hugo 中两者独立，Flint 简化为 image 未配置时回落 link 模板，链接内嵌图片不受影响）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public HookedLinkRenderer(RenderHooks hooks)` | ctor |  |

### `MarkdownParser` (class : IMarkdownParser)

Markdown 解析器实现 使用 Markdig 库，支持 CommonMark、GFM 扩展、代码高亮和数学公式

| 成员 | 种类 | 说明 |
|---|---|---|
| `public MarkdownParser() : this(DefaultPipeline, autoSelectPipeline: true)` | ctor | 创建 Markdown 解析器实例 |
| `public MarkdownParser(bool useLightweight) : this(useLightweight ? LightweightPipeline : DefaultPipeline, autoSelectPipeline: false)` | ctor | 创建 Markdown 解析器实例（可选择轻量级模式） |
| `public MarkdownParser(MarkdownPipeline pipeline) : this(pipeline, autoSelectPipeline: false)` | ctor | 使用自定义管道创建 Markdown 解析器实例 |
| `public MarkdownParser(RenderHooks renderHooks) : this(DefaultPipeline, autoSelectPipeline: false)` | ctor | 创建带渲染钩子的 Markdown 解析器实例 （layouts/_markup/render-*.html 存在时由站点装配点构造） |
| `public string ToHtml(string markdown)` | method |  |
| `public string ToHtml(ReadOnlySpan<char> markdown)` | method |  |
| `public IReadOnlyList<MarkdownHeading> ExtractHeadings(string markdown)` | method |  |
| `public string ToPlainText(string markdown)` | method |  |
| `public MarkdownAnalysis Analyze(string markdown)` | method |  |
| `public int CountWords(string markdown)` | method |  |
| `public TimeSpan CalculateReadingTime(string markdown, int wordsPerMinute = DefaultWordsPerMinute)` | method |  |
| `public IReadOnlyList<MarkdownLink> ExtractLinks(string markdown)` | method |  |
| `public IReadOnlyList<MarkdownImage> ExtractImages(string markdown)` | method |  |
| `public string GenerateTableOfContents(string markdown, int maxLevel = 3)` | method |  |

### `RenderHooks` (class)

Markdown 渲染钩子集合：链接/图片/标题的定制渲染模板。 每个委托把钩子变量（destination/text/plain_text/level/id 等）交给 ScribanTemplateRenderer.RenderHookTemplate 渲染，返回输出 HTML； 模板渲染失败按构建错误 fail-fast。仅存在对应 _markup/ 模板时才非 null。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public Func<IReadOnlyDictionary<string, object>, string>? Link` | property | render-link.html（同时拦截 &lt;https://…&gt; 自动链接） |
| `public Func<IReadOnlyDictionary<string, object>, string>? Image` | property | render-image.html（优先于 render-link 处理图片） |
| `public Func<IReadOnlyDictionary<string, object>, string>? Heading` | property | render-heading.html |
| `public Func<IReadOnlyDictionary<string, object>, string>? CodeBlock` | property | render-codeblock.html（全部代码块的通用钩子；可被语言专属钩子覆盖） |
| `public IReadOnlyDictionary<string, Func<IReadOnlyDictionary<string, object>, string>> CodeBlockByLang` | property | render-codeblock-&lt;lang&gt;.html（语言专属钩子，优先于通用钩子） |
| `public bool HasAny` | property | 是否装有任一钩子 |
| `public static RenderHooks? Load(string layoutsDirectory, ScribanTemplateRenderer renderer, IEnumerable<string>? themeLayoutDirectories = null, FluidTemplateRenderer? fluidRenderer = null)` | method | 从 layouts/_markup/ 探测钩子模板并构建钩子集合； 目录或模板不存在时返回 null（走 Markdig 默认渲染，零开销） |
| `public static RenderHooks? LoadFluid(string layoutsDirectory, FluidTemplateRenderer renderer, IEnumerable<string>? themeLayoutDirectories = null)` | method | **Fluid-only 装配**（裸 FluidTemplateRenderer 用，不经 router 的用法）： 只探测 .liquid 钩子，.html 钩子不认（与裸 Scriban 渲染器只认 .html 对称）。 签名不涉 Scriban 类型——调用方 FluidTemplateRenderer 是引擎隔离门禁的 热路径类型，其 IL 不得出现 Scriban 程序集引用（EngineIsolationTests）， 故不能直接调 Load（其签名含 ScribanTemplateRenderer） |

### `TocRenderer` (class)

标题列表 → 目录 HTML（Hugo .TableOfContents / .Fragments.ToHTML 形状）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static string Render(IReadOnlyList<MarkdownHeading> headings, int startLevel, int endLevel, bool ordered, string? cssClass = null)` | method | 渲染目录 HTML：只保留 .. 区间内的标题，按层级嵌套 &lt;ul&gt; （ 时用 &lt;ol&gt; ）。 小于文档实际最小标题级别时，为每个缺失层级补一层 无锚点的 &lt;li&gt; 包裹（Hugo .Fragments.ToHTML 1 6 实测行为）。 区间内无标题时返回空串（对齐 Hugo：空串而非空 nav）。 给定时输出 class 属性（Liquid 的 toc 过滤器用； Scriban 侧 ToHTML 不传，id 形态不变） |

## Flint.Core.Content.Shortcodes

### `DetailsShortcode` (class : ShortcodeProcessorBase)

details 短代码（Hugo v0.140+ 内建）：可折叠内容块。 用法： {{&lt; details summary="标题" open="true" &gt;}}内容{{&lt; /details &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `FigureShortcode` (class : ShortcodeProcessorBase)

figure 短代码 - 图片展示 用法: {{&lt; figure src="image.jpg" title="标题" caption="说明" alt="替代文本" &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `GistShortcode` (class : ShortcodeProcessorBase)

gist 短代码 - GitHub Gist 嵌入 用法: {{&lt; gist user gist_id [file] &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `HighlightShortcode` (class : ShortcodeProcessorBase)

highlight 短代码 - 代码高亮 用法: {{&lt; highlight go "linenos=table,hl_lines=8 15-17" &gt;}}代码{{&lt; /highlight &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `InlineShortcode` (class : IShortcodeProcessor)

内容内定义并即刻渲染的短代码（Hugo inline shortcodes）。 渲染体即短代码的 InnerContent ，用与 TemplateShortcode 相同的变量集合渲染（get/params/positional/…）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string Name` | property |  |
| `public string Description` | property |  |
| `public static bool IsInlineName(string name)` | method | 短代码名是否为内联定义形态（Hugo 约定： .inline 后缀） |
| `public static InlineShortcode? TryCreate(string name, string? innerContent)` | method | 由内容内的成对标签构造内联短代码。 为 null （自闭合形态）时返回 null——Hugo 要求内联短代码必须有闭合标签。 模板语法错误抛 FormatException（与 TemplateShortcode 一致） |
| `public ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `InstagramShortcode` (class : ShortcodeProcessorBase)

instagram 短代码 - Instagram 帖子嵌入 用法: {{&lt; instagram post_id &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `LiquidShortcodeParentView` (class)

父短代码上下文视图（Hugo .Parent 的 Liquid 等价）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public LiquidShortcodeParentView(ShortcodeParent parent)` | ctor |  |
| `public string Name` | property |  |
| `public int Ordinal` | property |  |

### `LiquidTemplateShortcode` (class : IShortcodeProcessor)

Liquid 短代码：经 FluidTemplateRenderer 渲染 layouts/shortcodes/*.liquid 内容

| 成员 | 种类 | 说明 |
|---|---|---|
| `public LiquidTemplateShortcode(string name, string content, FluidTemplateRenderer renderer)` | ctor |  |
| `public string Name` | property |  |
| `public string Description` | property |  |
| `public async ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `ParamShortcode` (class : ShortcodeProcessorBase)

param 短代码 - 获取页面参数 用法: {{&lt; param "paramName" &gt;}} 简化实现：页面参数上下文尚未接入短代码管道（ShortcodeContext.Page 恒为 null）， 当前返回空串——此前输出 Go 模板语法字面量 {{.Params.x}} 会污染最终 HTML

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `ParsedShortcode` (class)

解析后的短代码

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Name` | property | 短代码名称 |
| `public required ShortcodeDelimiterType DelimiterType` | property | 分隔符类型 |
| `public required IReadOnlyDictionary<string, string> Parameters` | property | 命名参数 |
| `public required IReadOnlyList<string> PositionalArgs` | property | 位置参数 |
| `public string? InnerContent` | property | 内部内容（对于配对短代码） |
| `public IReadOnlyList<ParsedShortcode> NestedShortcodes` | property | 嵌套的短代码列表 |
| `public bool IsSelfClosing` | property | 是否为自闭合短代码 |
| `public int StartPosition` | property | 在源文本中的起始位置 |
| `public int EndPosition` | property | 在源文本中的结束位置 |
| `public required string RawText` | property | 原始短代码文本 |

### `QrShortcode` (class : ShortcodeProcessorBase)

qr 短代码（Hugo v0.144+ 内建）：把文本渲染成二维码图片。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `RefShortcode` (class : ShortcodeProcessorBase)

ref 短代码 - 内部链接引用（绝对路径） 用法: {{&lt; ref "posts/my-post.md" &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `RelrefShortcode` (class : ShortcodeProcessorBase)

relref 短代码 - 内部链接引用（相对路径） 用法: {{&lt; relref "posts/my-post.md" &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `ShortcodeDelimiterType` (enum)

短代码分隔符类型

| 成员 | 种类 | 说明 |
|---|---|---|
| `Angle` | enum value | 角括号分隔符 {{< >}} 内容不会被 Markdown 处理 |
| `Percent` | enum value | 百分号分隔符 {{% %}} 内容会被 Markdown 处理 |

### `ShortcodeLexer` (class)

短代码词法分析器 负责将输入文本分解为短代码令牌

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static IReadOnlyList<ShortcodeToken> Tokenize(string input)` | method | 将输入文本分解为令牌列表 |

### `ShortcodeNotFoundException` (class : Exception)

短代码未注册异常 对齐 Hugo 语义："template for shortcode %q not found" 是硬错误—— 静默输出 HTML 注释会让缺 shortcode 的页面带着可见残缺上线

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string ShortcodeName` | property | 未注册的短代码名称 |
| `public int Position` | property | 短代码在源文本中的起始位置 |
| `public ShortcodeNotFoundException(string shortcodeName, int position = -1) : base(position >= 0 ? $"未注册的短代码: {shortcodeName}（源文本位置 {position}）" : $"未注册的短代码: {shortcodeName}")` | ctor |  |

### `ShortcodeParseResult` (class)

短代码解析结果

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required IReadOnlyList<ParsedShortcode> Shortcodes` | property | 解析出的短代码列表 |
| `public required string ProcessedText` | property | 处理后的文本（短代码被替换为占位符） |
| `public required string OriginalText` | property | 原始文本 |
| `public bool HasShortcodes` | property | 是否包含短代码 |

### `ShortcodeParser` (class)

短代码解析器 负责将令牌流解析为短代码树结构，支持嵌套短代码

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static ShortcodeParseResult Parse(string input)` | method | 解析输入文本中的所有短代码 |
| `public static IReadOnlyList<ParsedShortcode> ExtractShortcodes(string input)` | method | 仅提取短代码，不修改原文本 |
| `public static bool ContainsShortcodes(string input)` | method | 检查文本是否包含短代码 |

### `ShortcodeProcessor` (class)

短代码处理器 负责解析和执行 Markdown 内容中的短代码

| 成员 | 种类 | 说明 |
|---|---|---|
| `public const string DeferredPlaceholderPrefix = "HAHAFLINTSHORTCODE-"` | field | Angle 型短代码的 Markdown 管线占位符前缀/后缀（对齐 Hugo 的 HAHAHUGOSHORTCODE…HBHB 防碰撞设计） |
| `public const string DeferredPlaceholderSuffix = "-HBHB"` | field |  |
| `public bool ThrowOnUnregistered` | property | 遇到未注册短代码时是否抛出异常（fail-fast，对齐 Hugo 语义）。 默认 true；设为 false 时保持旧行为（输出 HTML 注释占位） |
| `public bool EnableInlineShortcodes` | property | 是否启用内联短代码（Hugo enableInlineShortcodes ）：启用后 内容里 {{&lt; name.inline &gt;}}…{{&lt; /name.inline &gt;}} 的成对标签 被视为"内容内定义的模板"并原位渲染。默认 false（对齐 Hugo 的默认关闭） |
| `public ShortcodeProcessor(IShortcodeRegistry registry)` | ctor | 创建短代码处理器实例 |
| `public ShortcodeProcessor() : this(new ShortcodeRegistry())` | ctor | 创建使用默认注册表的短代码处理器实例 |
| `public IShortcodeRegistry Registry` | property | 获取短代码注册表 |
| `public static string ExpandShortcodeTokens(string html, IReadOnlyDictionary<int, string> deferred)` | method | 将 Markdown 渲染产物中的 Angle 型占位符替换回短代码输出（对齐 Hugo expandShortcodeTokens）。 占位符独占一个段落（&lt;p&gt;占位&lt;/p&gt;）时移除 p 包裹，避免块级 HTML 被包在段落里 |
| `public async ValueTask<string> ProcessAsync(string content, object? pageContext = null, object? siteContext = null, CancellationToken cancellationToken = default)` | method | 处理内容中的所有短代码（全展开，所有输出直接进入文本） |
| `public async ValueTask<(string Text, IReadOnlyDictionary<int, string> Deferred)> ProcessForMarkdownAsync(string content, object? pageContext = null, object? siteContext = null, CancellationToken cancellationToken = default)` | method | 面向 Markdown 管线的短代码处理（双语义，对齐 Hugo）： {{&lt; &gt;}} （Angle）：执行后输出替换为防碰撞占位符，Markdown 渲染完成后 调用 ExpandShortcodeTokens 展开——输出不参与 Markdown 处理， 避免 figure 等 HTML 被 Markdig 重排/包裹 {{% %}} （Percent）：执行后输出直接内联进 Markdown 参与渲染 |

### `ShortcodeProcessorBase` (class : IShortcodeProcessor)

短代码处理器基类 提供通用的参数获取方法

| 成员 | 种类 | 说明 |
|---|---|---|
| `public abstract string Name` | property |  |
| `public abstract string Description` | property |  |
| `public abstract ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `ShortcodeRegistry` (class : IShortcodeRegistry)

短代码注册表实现 管理所有已注册的短代码处理器

| 成员 | 种类 | 说明 |
|---|---|---|
| `public ShortcodeRegistry(bool registerBuiltins = true)` | ctor | 创建短代码注册表实例 |
| `public void Register(IShortcodeProcessor processor)` | method |  |
| `public IShortcodeProcessor? Get(string name)` | method |  |
| `public bool Contains(string name)` | method |  |
| `public IEnumerable<string> GetRegisteredNames()` | method |  |
| `public int Count` | property | 获取已注册的短代码数量 |

### `ShortcodeToken` (class)

短代码令牌

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required ShortcodeTokenType Type` | property | 令牌类型 |
| `public string? Name` | property | 短代码名称（对于 Text 类型为 null） |
| `public ShortcodeDelimiterType DelimiterType` | property | 分隔符类型 |
| `public IReadOnlyDictionary<string, string> Parameters` | property | 命名参数 |
| `public IReadOnlyList<string> PositionalArgs` | property | 位置参数 |
| `public string? RawText` | property | 原始文本（对于 Text 类型） |
| `public int StartPosition` | property | 在源文本中的起始位置 |
| `public int EndPosition` | property | 在源文本中的结束位置 |
| `public string? RawShortcode` | property | 原始短代码文本 |

### `ShortcodeTokenType` (enum)

短代码令牌类型

| 成员 | 种类 | 说明 |
|---|---|---|
| `Open` | enum value | 开始标签 {{< name >}} 或 {{% name %}} |
| `Close` | enum value | 结束标签 {{< /name >}} 或 {{% /name %}} |
| `SelfClosing` | enum value | 自闭合标签 {{< name />}} 或 {{% name /%}} |
| `Text` | enum value | 纯文本内容 |

### `TemplateShortcode` (class : IShortcodeProcessor)

模板驱动的用户短代码 从站点 layouts/shortcodes/&lt;name&gt;.html 加载 Scriban 模板并渲染—— 对齐 Hugo"短代码即模板"的语义：站点可用模板覆盖内置短代码。 模板内可用变量（Hugo 短码 API 对齐）： get "key" / get 0 （命名优先，数字取位置参数） is_named_params （是否命名参数调用）、 params （全参数表） params.foo 、 positional.0 、 inner 、 name

| 成员 | 种类 | 说明 |
|---|---|---|
| `public TemplateShortcode(string name, string templateContent)` | ctor |  |
| `public string Name` | property |  |
| `public string Description` | property |  |
| `public async ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `TweetShortcode` (class : ShortcodeProcessorBase)

tweet 短代码 - Twitter 推文嵌入 用法: {{&lt; tweet user="username" id="tweet_id" &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `VimeoShortcode` (class : ShortcodeProcessorBase)

vimeo 短代码 - Vimeo 视频嵌入 用法: {{&lt; vimeo video_id &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

### `YoutubeShortcode` (class : ShortcodeProcessorBase)

youtube 短代码 - YouTube 视频嵌入 用法: {{&lt; youtube video_id &gt;}} 或 {{&lt; youtube id="video_id" &gt;}}

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override string Name` | property |  |
| `public override string Description` | property |  |
| `public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)` | method |  |

## Flint.Core.IO

### `OutputDirectoryEnsurer` (class)

输出目录确保器（构建级缓存，见类型头注释）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static void Reset(bool preferWriteFirst = false)` | method | 重置缓存。必须在每次构建入口（CleanOutput 删目录之前）调用—— 否则清理后的目录会被缓存命中跳过重建，写入阶段报目录不存在 |
| `public static void Ensure(string? directory)` | method | 确保目录存在（不存在则创建整条链；已知存在则零系统调用返回） |

## Flint.Core.Models

### `AssetFile` (record struct)

资源文件的只读记录结构

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string SourcePath` | property | 源文件路径 |
| `public required string MediaType` | property | 媒体类型（MIME 类型） |
| `public required ReadOnlyMemory<byte> Content` | property | 文件内容 |
| `public required DateTimeOffset ModifiedTime` | property | 最后修改时间 |
| `public int Length` | property | 内容长度（字节数） |
| `public string Extension` | property | 文件扩展名（小写） |
| `public string FileName` | property | 文件名（不含路径） |
| `public AssetType Type` | property | 获取资源类型 |

### `AssetType` (enum)

资源类型枚举

| 成员 | 种类 | 说明 |
|---|---|---|
| `Image` | enum value | 图片资源 |
| `Style` | enum value | 样式资源（CSS、Sass 等） |
| `Script` | enum value | 脚本资源（JavaScript、TypeScript 等） |
| `Font` | enum value | 字体资源 |
| `Video` | enum value | 视频资源 |
| `Audio` | enum value | 音频资源 |
| `Document` | enum value | 文档资源 |
| `Data` | enum value | 数据文件 |
| `Other` | enum value | 其他资源 |

### `BuildError` (record struct)

构建错误

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string ErrorCode` | property | 错误代码 |
| `public required string Message` | property | 错误消息 |
| `public required string FilePath` | property | 文件路径 |
| `public required int Line` | property | 行号（从 1 开始） |
| `public required int Column` | property | 列号（从 1 开始） |
| `public string? Context` | property | 错误上下文（相关代码片段） |
| `public string? Suggestion` | property | 修复建议 |
| `public ErrorSeverity Severity` | property | 错误严重程度 |

### `BuildOptions` (class)

构建选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string SourcePath` | property | 源目录路径 |
| `public MissingLayoutBehavior MissingLayout` | property | 缺失模板的处理哲学（对齐讨论：Flint fail-fast vs Hugo 宽容降级）： Error（默认）构建失败暴露问题；Skip 跳过缺模板页面继续（真实大站点 声明自定义 layout 依赖原主题时不阻塞全站） |
| `public required string OutputPath` | property | 输出目录路径 |
| `public bool Minify` | property | 是否压缩输出 |
| `public bool IncludeDrafts` | property | 是否包含草稿 |
| `public bool IncludeFuture` | property | 是否包含未来日期的内容 |
| `public bool IncludeExpired` | property | 是否包含过期内容 |
| `public string? Environment` | property | 环境名称（development、production 等） |
| `public int Parallelism` | property | 并行度（默认为 CPU 核心数） |
| `public bool EnableCache` | property | 是否启用缓存 |
| `public IReadOnlySet<string>? PreferredUrls` | property | 最近访问的站点 URL 集合（T4.4 fast render mode）： 模板变化的增量构建只重渲染这些 URL 对应的页面； null 或空集时不裁剪（保守完整增量） |
| `public string? CachePath` | property | 缓存目录路径 |
| `public bool OptimizeStaticImages` | property | 是否对 static/ 下的图片走处理管线（默认 false ：static 原样拷贝， 对齐 Hugo 语义； build.optimizeStaticImages = true 恢复旧行为） |
| `public bool CleanOutput` | property | 是否在构建前清理输出目录（对齐 Hugo 语义：默认 false 不清理， --clean 按需全量重建）。历史默认 true 使每次构建 先递归删除再重写整个输出目录——实测 300 篇站点该删除段 135~420ms、万页语料按微基准推算约 3s，与写盘本身同量级， 且与 USAGE.md 文档契约及 Hugo 默认行为矛盾（2026-10-22 修正） |
| `public bool GenerateSourceMaps` | property | 是否生成 Source Map |
| `public string? BaseUrl` | property | 基础 URL（覆盖配置文件） |
| `public bool Verbose` | property | 是否启用详细日志 |
| `public bool Debug` | property | 是否启用调试模式 |
| `public SiteConfig? PreloadedConfig` | property | 预加载的站点配置（CLI 装配处已 AutoLoadAsync 时传入，避免 SiteBuilder 重复加载——2026-10-21 性能优化：此前 BuildHandler 与 SiteBuilder 各 加载一遍，300 篇站点的配置阶段 149ms 中约一半是重复加载的固定开销）。 null 时 SiteBuilder 自行加载（API 直调路径） |

### `BuildResult` (class)

构建结果

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required bool Success` | property | 构建是否成功 |
| `public required int PagesBuilt` | property | 构建的页面数量 |
| `public required int AssetsProcessed` | property | 处理的资源数量 |
| `public required TimeSpan Duration` | property | 构建耗时 |
| `public required long MemoryUsed` | property | 内存使用量（字节） |
| `public required IReadOnlyList<BuildError> Errors` | property | 错误列表 |
| `public required IReadOnlyList<BuildWarning> Warnings` | property | 警告列表 |
| `public required string OutputPath` | property | 输出目录 |

### `BuildWarning` (record struct)

构建警告

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string WarningCode` | property | 警告代码 |
| `public required string Message` | property | 警告消息 |
| `public string? FilePath` | property | 文件路径 |
| `public int? Line` | property | 行号 |
| `public int? Column` | property | 列号 |

### `CascadeConfig` (class)

级联配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public FrontMatter? Data` | property | 级联的 Front Matter 数据 |
| `public string? Target` | property | 目标路径模式 |
| `public string? Kind` | property | 内容类型过滤 |

### `ContentFile` (record struct)

表示一个内容文件的只读记录结构 使用 ReadOnlyMemory 避免内存分配

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Path` | property | 文件相对路径 |
| `public required ReadOnlyMemory<byte> RawContent` | property | 原始文件内容（字节形式） |
| `public required DateTimeOffset ModifiedTime` | property | 文件最后修改时间 |
| `public string GetContentAsString()` | method | 获取内容的字符串表示（UTF-8 解码，自动去除 BOM） |
| `public ReadOnlySpan<byte> ContentSpan` | property | 获取内容的 Span 表示 |
| `public int Length` | property | 内容长度（字节数） |
| `public string Extension` | property | 文件扩展名（小写） |
| `public string FileName` | property | 文件名（不含路径） |

### `ErrorSeverity` (enum)

错误严重程度

| 成员 | 种类 | 说明 |
|---|---|---|
| `Info` | enum value | 信息 |
| `Warning` | enum value | 警告 |
| `Error` | enum value | 错误 |
| `Fatal` | enum value | 致命错误 |

### `FrontMatter` (class)

Front Matter 元数据 支持 YAML、TOML、JSON 格式

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Title` | property | 文章标题 |
| `public DateTimeOffset? Date` | property | 发布日期 |
| `public string? DateSource` | property | date 键的 Hugo 特殊日期源标记（":git"/":filemodtime"/":filename"）， 由 FrontMatterExtensions.WithDateSources 在解析后兑现为实际时间 |
| `public DateTimeOffset? LastMod` | property | 最后修改日期 |
| `public string? LastModSource` | property | lastmod 键的 Hugo 特殊日期源标记，语义同 DateSource |
| `public bool Draft` | property | 是否为草稿 |
| `public DateTimeOffset? ExpiryDate` | property | 过期日期（过期后不再发布） |
| `public DateTimeOffset? PublishDate` | property | 发布日期（定时发布） |
| `public IReadOnlyList<string> Tags` | property | 标签列表 |
| `public IReadOnlyList<string> Categories` | property | 分类列表 |
| `public string? Layout` | property | 布局模板名称 |
| `public string? Slug` | property | URL 别名 |
| `public IReadOnlyList<string> Aliases` | property | URL 别名列表（重定向） |
| `public string? Description` | property | 文章描述/摘要 |
| `public string? Summary` | property | 文章摘要 |
| `public int Weight` | property | 权重（用于排序） |
| `public string? Author` | property | 作者 |
| `public IReadOnlyList<string> Authors` | property | 作者列表 |
| `public IReadOnlyList<string> Keywords` | property | 关键词（SEO） |
| `public string? Type` | property | 内容类型 |
| `public IReadOnlyDictionary<string, MenuEntry>? Menus` | property | 菜单配置 |
| `public IReadOnlyList<string> Outputs` | property | 输出格式 |
| `public CascadeConfig? Cascade` | property | 级联配置 |
| `public IReadOnlyDictionary<string, object> Params` | property | 自定义参数 |
| `public FrontMatterFormat Format` | property | 原始格式类型 |

### `FrontMatterExtensions` (class)

FrontMatter 不可变拷贝辅助

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static FrontMatter WithDateSources(this FrontMatter fm, string filePath, DateTimeOffset modifiedTimeUtc, IGitDateProvider? gitDates)` | method | 兑现 Hugo 特殊日期源（date/lastmod 的字符串值 ":git"/":filemodtime"）： ":git" 取文件在 git 中的最后一次提交时间；":filemodtime" 取文件修改时间。 解析层（ FrontMatterParser ）遇到特殊源字符串不产出时间，只记录 FrontMatter.DateSource/FrontMatter.LastModSource 标记，此处兑现。 git 不可用（非仓库/无 git）时该源静默缺省，页面显式配置优先。 |
| `public static FrontMatter WithFilenameConvention(this FrontMatter fm, string fileName)` | method | Hugo 的 :filename 日期源：front matter 未设 date/slug 时， 从文件逻辑名前缀 YYYY-MM-DD- 解析发布日期与 slug。 不可变模型：返回补全后的新实例；无需补全时原样返回 |

### `FrontMatterFormat` (enum)

Front Matter 格式类型

| 成员 | 种类 | 说明 |
|---|---|---|
| `Yaml` | enum value | YAML 格式（--- 分隔） |
| `Toml` | enum value | TOML 格式（+++ 分隔） |
| `Json` | enum value | JSON 格式（{ } 包围） |

### `ImageFormat` (enum)

图像输出格式

| 成员 | 种类 | 说明 |
|---|---|---|
| `Original` | enum value | 保持原始格式 |
| `Jpeg` | enum value | JPEG 格式 |
| `Png` | enum value | PNG 格式 |
| `WebP` | enum value | WebP 格式 |
| `Avif` | enum value | AVIF 格式 |
| `Gif` | enum value | GIF 格式 |

### `ImageProcessingOptions` (record struct)

图像处理选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public int? Width` | property | 目标宽度（像素） |
| `public int? Height` | property | 目标高度（像素） |
| `public ResizeMode ResizeMode` | property | 缩放模式 |
| `public ImageFormat OutputFormat` | property | 输出格式 |
| `public int Quality` | property | 输出质量（1-100） |
| `public bool GenerateWebP` | property | 是否生成 WebP 版本 |
| `public bool GenerateAvif` | property | 是否生成 AVIF 版本 |
| `public static ImageProcessingOptions Default` | property | 默认选项 |

### `MenuEntry` (class)

菜单项配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string? Name` | property | 菜单项名称 |
| `public int Weight` | property | 菜单项权重 |
| `public string? Parent` | property | 父菜单项标识 |
| `public string? Identifier` | property | 菜单项标识 |
| `public string? Pre` | property | 前置内容 |
| `public string? Post` | property | 后置内容 |

### `MissingLayoutBehavior` (enum)

缺失模板行为

| 成员 | 种类 | 说明 |
|---|---|---|
| `Error` | enum value | 构建失败（默认，fail-fast） |
| `Skip` | enum value | 跳过该页继续构建（对齐 Hugo 大规模宽容语义） |

### `ParsedContent` (class)

解析后的内容 包含 Front Matter、HTML 内容和元数据

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string SourcePath` | property | 源文件路径 |
| `public required FrontMatter Metadata` | property | Front Matter 元数据 |
| `public required string HtmlContent` | property | 渲染后的 HTML 内容 |
| `public required string RawMarkdown` | property | 原始 Markdown 内容（不含 Front Matter） |
| `public required TimeSpan ReadingTime` | property | 预计阅读时间 |
| `public required int WordCount` | property | 字数统计 |
| `public required string PlainText` | property | 纯文本内容（用于搜索索引） |
| `public required string Summary` | property | 内容摘要（自动生成或从 Front Matter 获取） |
| `public IReadOnlyList<Abstractions.MarkdownHeading> Headings` | property | 文档标题列表（按出现顺序）：目录 HTML 与模板 .Fragments 的数据源。 复用 Markdown 解析的既有产出（ MarkdownAnalysis.Headings ），不二次解析 |

### `ProcessedAsset` (record)

处理后的资源

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string OutputPath` | property | 输出文件路径 |
| `public required string MediaType` | property | 媒体类型（MIME 类型） |
| `public required ReadOnlyMemory<byte> Content` | property | 处理后的内容 |
| `public required string ContentHash` | property | 内容哈希（SHA256） |
| `public string? Integrity` | property | SRI 完整性哈希（可选） |
| `public string? FingerprintedPath` | property | 带指纹的文件名 |
| `public required string SourcePath` | property | 原始资源路径 |
| `public bool AlreadyOnDisk` | property | 产物已在磁盘上且未变化（资产索引命中，B2.2）：Content 为空， 写盘阶段跳过该条目，不做任何 IO |
| `public TimeSpan ProcessingTime` | property | 处理耗时 |
| `public int Length` | property | 内容长度（字节数） |
| `public bool IsMinified` | property | 是否已压缩 |
| `public int OriginalSize` | property | 原始大小（压缩前） |
| `public double CompressionRatio` | property | 压缩比（如果已压缩） |

### `ResizeMode` (enum)

图像缩放模式

| 成员 | 种类 | 说明 |
|---|---|---|
| `Fit` | enum value | 适应：保持宽高比，图像完全在目标尺寸内 |
| `Fill` | enum value | 填充：保持宽高比，填满目标尺寸（可能裁剪） |
| `Crop` | enum value | 裁剪：从中心裁剪到目标尺寸 |
| `Pad` | enum value | 填充：保持宽高比，添加边距填充到目标尺寸 |
| `Stretch` | enum value | 拉伸：不保持宽高比，拉伸到目标尺寸 |

## Flint.Core.Modules

### `ModuleManager` (class : IDisposable)

模块管理器 - 管理主题和模块的安装、更新和依赖解析 供应链安全：版本锁定于 Flint.lock（含 SHA256），下载有超时与大小上限，失败显式报错不静默降级

| 成员 | 种类 | 说明 |
|---|---|---|
| `public ModuleManager(string sitePath)` | ctor |  |
| `public async ValueTask<ModuleDescriptor> GetAsync(string repository, string? version = null, CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask UpdateAsync(string moduleName, string? version = null, CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask<IReadOnlyList<ModuleDescriptor>> ListAsync(CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask InitAsync(string path, CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask RemoveAsync(string moduleName, CancellationToken cancellationToken = default)` | method |  |
| `public void Dispose()` | method |  |

## Flint.Core.Security

### `CommandInputValidator` (class)

外部命令输入白名单校验

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static bool IsValidRemoteUrl(string url)` | method | 远程仓库 URL 校验：拒绝以 '-' 开头（会被 git 解释为选项）、含空白/控制字符 （不可能是合法 URL）、以及协议不在白名单内的输入。 本地路径（盘符/Unix 绝对/./../）与 scp 形式（git@host:path）是合法 remote，放行 |
| `public static bool IsValidS3Bucket(string bucket)` | method | S3 桶名校验：只允许 S3 命名规则字符集（字母数字、点、连字符， 首尾为字母数字，长度 3-63），空白/引号/选项无法混入 |

## Flint.Core.Server

### `DevServer` (class : IDevServer, IDisposable)

开发服务器 使用 Kestrel 提供 HTTP/2 支持和热重载功能

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool IsRunning` | property |  |
| `public string? ServerUrl` | property |  |
| `public DevServer(ISiteBuilder siteBuilder)` | ctor | 创建开发服务器 |
| `public async Task StartAsync(DevServerOptions options, CancellationToken cancellationToken = default)` | method |  |
| `public async Task StopAsync(CancellationToken cancellationToken = default)` | method |  |
| `public void Dispose()` | method |  |

### `DevServerOptions` (class)

开发服务器选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string SourcePath` | property | 源目录路径 |
| `public required string OutputPath` | property | 输出目录路径 |
| `public int Port` | property | 服务器端口 |
| `public bool LiveReload` | property | 是否启用热重载 |
| `public bool OpenBrowser` | property | 是否自动打开浏览器 |
| `public bool UseHttps` | property | 是否使用 HTTPS |
| `public string BindAddress` | property | 绑定地址 |
| `public bool IncludeDrafts` | property | 是否包含草稿 |
| `public bool IncludeFuture` | property | 是否包含未来内容 |
| `public bool Verbose` | property | 是否启用详细日志 |
| `public bool FastRenderMode` | property | fast render mode（T4.4，默认开启，对齐 Hugo）：记录浏览器最近访问的 URL（容量 20）， 模板变化的增量构建只重渲染这些页面，改模板秒刷当前页而其余页不动 |
| `public SiteConfig? PreloadedConfig` | property | 预加载的站点配置（ServeHandler 已加载时传入，避免 DevServer 首次构建 重复 AutoLoadAsync——2026-10-21 性能优化） |
| `public string? CachePath` | property | 持久内容缓存目录（serve --cache）：首次全量构建跳过未变化文件的读盘 重解析（大语料首启省秒级）；后续增量重建不受影响（走 changedFiles 路径 + 进程内缓存）。null = 不启用（默认） |
| `public bool OptimizeStaticImages` | property | static/ 图片处理开关（默认 false = 原样拷贝，对齐 Hugo； build.optimizeStaticImages = true 恢复旧处理） |

### `FileWatcher` (class : IFileWatcher)

文件监视器 使用 FileSystemWatcher 监听文件变化，支持防抖动处理

| 成员 | 种类 | 说明 |
|---|---|---|
| `public FileWatcher(TimeSpan? debounceDelay = null)` | ctor | 创建文件监视器 |
| `public async IAsyncEnumerable<FileChangeEvent> WatchAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken = default)` | method |  |
| `public void Start(string path)` | method |  |
| `public void Stop()` | method |  |
| `public void Dispose()` | method |  |

### `LiveReloadMessage` (class)

热重载消息

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Type` | property | 消息类型: reload, css, js, error, building, built |
| `public string? Path` | property | 文件路径（用于 CSS/JS 更新） |
| `public string? Error` | property | 错误信息 |
| `public double? Duration` | property | 构建耗时（毫秒） |
| `public DateTimeOffset Timestamp` | property | 时间戳 |

### `LiveReloadNotifier` (class : ILiveReloadNotifier, IDisposable)

热重载通知器 通过 WebSocket 通知浏览器刷新

| 成员 | 种类 | 说明 |
|---|---|---|
| `public int ConnectedClients` | property |  |
| `public void AddClient(string clientId, WebSocket webSocket)` | method | 添加 WebSocket 客户端 |
| `public void RemoveClient(string clientId)` | method | 移除 WebSocket 客户端 |
| `public async ValueTask NotifyReloadAsync(CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask NotifyCssUpdateAsync(string path, CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask NotifyJsUpdateAsync(string path, CancellationToken cancellationToken = default)` | method | 通知 JavaScript 更新 |
| `public async ValueTask NotifyServerStoppingAsync(CancellationToken cancellationToken = default)` | method | 通知所有客户端服务器即将停止。 客户端收到后停止断线重连刷新，避免 dev server 关闭后浏览器陷入刷新循环 |
| `public async ValueTask NotifyErrorAsync(string error, CancellationToken cancellationToken = default)` | method | 通知构建错误 |
| `public async ValueTask NotifyBuildStartAsync(CancellationToken cancellationToken = default)` | method | 通知构建开始 |
| `public async ValueTask NotifyBuildCompleteAsync(TimeSpan duration, CancellationToken cancellationToken = default)` | method | 通知构建完成 |
| `public void Dispose()` | method |  |

### `LiveReloadScript` (class)

热重载客户端脚本生成器

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static string Generate(string wsUrl)` | method | 生成热重载客户端脚本 |

### `RecentUrlQueue` (class)

容量受限的最近访问 URL 环形队列：满后覆盖最旧条目。 DevServer 在 HTTP 请求处理时记录浏览器实际访问的页面 URL， 模板变化的增量构建只重渲染这些页面（fast render mode）。 线程安全：HTTP 请求与 watcher 回调在不同线程。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public RecentUrlQueue(int capacity = 20)` | ctor |  |
| `public void Record(string url)` | method | 记录一次访问；队列满时覆盖最旧条目 |
| `public IReadOnlySet<string> Snapshot()` | method | 当前队列快照（去重）；空队列返回空集 |

## Flint.Core.Site

### `DataFileLoader` (class)

数据文件加载器 加载 data/ 目录下的 YAML/TOML/JSON 文件

| 成员 | 种类 | 说明 |
|---|---|---|
| `public DataFileLoader()` | ctor |  |
| `public async Task<IReadOnlyDictionary<string, object>> LoadAsync(string dataPath, CancellationToken cancellationToken = default)` | method | 加载数据目录 |

### `FeedGenerator` (class)

Feed 生成器 生成 RSS 2.0 和 Atom 1.0 格式的订阅源

| 成员 | 种类 | 说明 |
|---|---|---|
| `public FeedGenerator(FeedOptions options)` | ctor | 创建 Feed 生成器 |
| `public string GenerateRss(IReadOnlyList<PageContext> pages)` | method | 生成 RSS 2.0 Feed |
| `public string GenerateAtom(IReadOnlyList<PageContext> pages)` | method | 生成 Atom 1.0 Feed |

### `FeedOptions` (record)

Feed 生成选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Title` | property | 站点标题 |
| `public required string BaseUrl` | property | 站点基础 URL |
| `public string? Description` | property | 站点描述 |
| `public string Language` | property | 语言代码 |
| `public string? Author` | property | 作者 |
| `public string? Copyright` | property | 版权信息 |
| `public string? FeedPath` | property | Feed 路径 |
| `public int MaxItems` | property | 最大条目数 |
| `public bool IncludeFullContent` | property | 是否包含完整内容 |
| `public bool IncludeDrafts` | property | 是否包含草稿 |
| `public IReadOnlySet<string> ExcludedTypes` | property | 排除的页面类型 |

### `IncrementalBuilder` (class)

增量构建器 追踪文件依赖关系，实现增量构建

| 成员 | 种类 | 说明 |
|---|---|---|
| `public void RegisterDependency(string file, IEnumerable<string> dependsOn)` | method | 注册文件依赖关系 |
| `public IReadOnlySet<string> GetAffectedFiles(IEnumerable<string> changedFiles)` | method | 获取需要重新构建的文件列表 |

### `MenuBuilder` (class)

菜单构建器 构建多级嵌套菜单结构

| 成员 | 种类 | 说明 |
|---|---|---|
| `public void AddMenuItem(string menuName, MenuItemConfig config)` | method | 添加菜单项配置 |
| `public void AddFromPages(IEnumerable<PageContext> pages, Func<PageContext, IReadOnlyDictionary<string, MenuItemConfig>?> getMenuConfig)` | method | 从页面构建菜单 |
| `public MenuCollection Build(string? currentPath = null)` | method | 构建菜单集合 |
| `public static bool ComputeIsActive(string? url, string? currentPath)` | method | 菜单项是否为当前页的 active 项（B1.12 单一事实源）：URL 与当前页相同， 或当前页位于 URL 指向的目录之下（按 "/" 边界，避免 "/posts" 误匹配 "/posts-other"）。只对站内绝对路径（以 "/" 开头）判定，外链与相对链接 不参与高亮；空 URL 恒 false（空串前缀恒匹配的旧缺陷） |

### `OutputFormat` (record)

输出格式定义：名称、媒体类型与输出文件形态

| 成员 | 种类 | 说明 |
|---|---|---|
| `(string Name, string MediaType, string BaseName, string Extension)` | primary ctor |  |

### `OutputFormats` (class)

内置输出格式注册表与 kind → 输出格式解析。 当前消费点：home 的 RSS 输出开关（feed.xml/atom.xml 是否产出）； html 为所有 kind 的默认格式。json/amp 已注册可配置，暂无内置渲染器。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static readonly OutputFormat Html = new("html", "text/html", "index", ".html")` | field | HTML 页面（所有 kind 的默认输出） |
| `public static readonly OutputFormat Rss = new("rss", "application/rss+xml", "index", ".xml")` | field | RSS 订阅（home 默认输出之一） |
| `public static readonly OutputFormat Json = new("json", "application/json", "index", ".json")` | field | JSON（可配置，暂无内置渲染器） |
| `public static OutputFormat? Resolve(string name)` | method | 按名称解析内置格式（大小写不敏感，对齐 Hugo outputs 配置书写习惯） |
| `public static bool Includes(IReadOnlyList<string> formats, string name)` | method | 判断指定 kind 的输出格式列表是否包含某格式（大小写不敏感） |

### `PaginationService` (class)

分页服务 提供分页逻辑和 URL 生成功能

| 成员 | 种类 | 说明 |
|---|---|---|
| `public PaginationService(string paginatePath = "page", int defaultPageSize = 10)` | ctor | 创建分页服务 |
| `public Paginator<T> Paginate<T>(IReadOnlyList<T> items, int pageNumber, int? pageSize = null)` | method | 创建分页结果 |
| `public int CalculateTotalPages(int totalItems, int? pageSize = null)` | method | 计算总页数 |

### `Paginator` (class)

分页器

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required IReadOnlyList<T> Items` | property | 当前页的项目 |
| `public required int PageNumber` | property | 当前页码（从 1 开始） |
| `public required int PageSize` | property | 每页大小 |
| `public required int TotalPages` | property | 总页数 |
| `public required int TotalItems` | property | 总项目数 |
| `public bool HasPrev` | property | 是否有上一页 |
| `public bool HasNext` | property | 是否有下一页 |
| `public int? PrevPageNumber` | property | 上一页页码 |
| `public int? NextPageNumber` | property | 下一页页码 |
| `public bool IsFirst` | property | 是否为第一页 |
| `public bool IsLast` | property | 是否为最后一页 |
| `public static Paginator<T> Create(IReadOnlyList<T> allItems, int pageNumber, int pageSize)` | method | 创建分页器 |

### `RenderedPage` (class)

渲染后的页面

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string OutputPath` | property | 输出路径 |
| `public required string Content` | property | HTML 内容。T4.1 起渲染即写盘，落盘后由 TryWriteRenderedPageNowAsync 置空（万页站点不再驻留全部 HTML）——故可变 set 而非 init |
| `public int Sequence` | property | 确定性排序键：renderTargets 序 × 8 + 输出格式序（补页/分类页取高段位）。 并发渲染完成顺序不定，同路径去重时按本键取先序者胜—— 胜者由页面集合顺序决定，与线程调度无关，跨构建产物稳定 |

### `SiteBuilder` (class)

站点构建器（partial）：增量构建聚合

| 成员 | 种类 | 说明 |
|---|---|---|
| `public async ValueTask<BuildResult> IncrementalBuildAsync(BuildOptions options, IReadOnlyList<string> changedFiles, CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask CleanAsync(string outputPath, CancellationToken cancellationToken = default)` | method |  |
| `public SiteBuilder(IContentParser contentParser, ITemplateRenderer templateRenderer, IAssetPipeline assetPipeline, IConfigLoader configLoader, SiteBuilderOptions? options = null)` | ctor | 创建站点构建器 |
| `public async ValueTask<BuildResult> BuildAsync(BuildOptions options, CancellationToken cancellationToken = default)` | method |  |

### `SiteBuilderOptions` (class)

站点构建器选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool EnableCache` | property | 是否启用缓存 |
| `public bool EnableContentCache` | property | 是否启用内容哈希缓存（建议只在 watch 模式下启用） |
| `public bool EnableDependencyTracking` | property | 渲染期依赖精确登记（T4.3）：watch/serve 模式保持默认 true（增量反查依赖图 需要精确依赖）；一次性 CLI 构建显式 false，跳过每页 File.Exists 过滤 |
| `public string? CacheDirectory` | property | 缓存目录 |

### `SitemapGenerator` (class)

Sitemap 生成器 生成符合 sitemap.org 规范的 XML 站点地图

| 成员 | 种类 | 说明 |
|---|---|---|
| `public SitemapGenerator(string baseUrl, SitemapOptions? options = null)` | ctor | 创建 Sitemap 生成器 |
| `public string Generate(IReadOnlyList<PageContext> pages)` | method | 生成 sitemap.xml 内容 |

### `SitemapOptions` (class)

Sitemap 生成选项

| 成员 | 种类 | 说明 |
|---|---|---|
| `public bool Indent` | property | 是否缩进 XML |
| `public bool IncludeChangeFreq` | property | 是否包含更新频率 |
| `public bool IncludePriority` | property | 是否包含优先级 |
| `public bool IncludeDrafts` | property | 是否包含草稿 |
| `public bool IncludeAlternateLanguages` | property | 是否包含多语言替代链接 |
| `public double DefaultPriority` | property | 默认优先级 |
| `public IReadOnlySet<string> ExcludedTypes` | property | 排除的页面类型 |

### `TaxonomyConfig` (class)

分类配置

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Singular` | property | 单数形式 |
| `public required string Plural` | property | 复数形式 |
| `public TaxonomySortBy SortBy` | property | 排序方式 |
| `public bool UsePluralInUrl` | property | 是否在 URL 中使用复数形式 |

### `TaxonomyPageGenerator` (class)

分类页面生成器

| 成员 | 种类 | 说明 |
|---|---|---|
| `public TaxonomyPageGenerator(TaxonomyService taxonomyService, PaginationService paginationService)` | ctor | 创建分类页面生成器 |
| `public IReadOnlyList<TaxonomyPageInfo> GeneratePages(TaxonomyCollection taxonomies, int pageSize = 10)` | method | 生成所有分类页面信息 |

### `TaxonomyPageInfo` (class)

分类页面信息

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string TaxonomyName` | property | 分类名称 |
| `public string? TaxonomySingular` | property | 分类单数名（对齐 Hugo .Data.Singular ，如 category） |
| `public string? TaxonomyPlural` | property | 分类复数名（对齐 Hugo .Data.Plural ，如 categories） |
| `public string? TermName` | property | 术语名称（如果是术语页面） |
| `public string? TermSlug` | property | 术语 Slug |
| `public required TaxonomyPageType PageType` | property | 页面类型 |
| `public required string? Permalink` | property | 永久链接 |
| `public IReadOnlyList<TaxonomyTerm>? Terms` | property | 术语列表（分类列表页使用） |
| `public IReadOnlyList<PageContext>? Pages` | property | 页面列表（术语页面使用） |
| `public required int PageNumber` | property | 当前页码 |
| `public required int TotalPages` | property | 总页数 |
| `public int TotalItems` | property | 总项目数 |

### `TaxonomyPageType` (enum)

分类页面类型

| 成员 | 种类 | 说明 |
|---|---|---|
| `TaxonomyList` | enum value | 分类列表页（显示所有术语） |
| `TermPage` | enum value | 术语页面（显示术语下的所有内容） |

### `TaxonomyService` (class)

分类系统服务 管理标签、分类等分类法

| 成员 | 种类 | 说明 |
|---|---|---|
| `public TaxonomyService(string baseUrl = "", Dictionary<string, TaxonomyConfig>? taxonomyConfigs = null)` | ctor | 创建分类系统服务 |
| `public TaxonomyCollection BuildTaxonomies(IReadOnlyList<PageContext> pages)` | method | 从页面列表构建分类集合 |
| `public (string Singular, string Plural) GetTaxonomyNames(string taxonomyName)` | method | 取分类的单数/复数名（对齐 Hugo .Data.Singular / .Data.Plural ）。 未注册的自定义分类退化为名字本身（不抛异常，宽容对齐 Hugo） |
| `public static string GenerateSlug(string term)` | method | 生成 URL 友好的 slug（记忆化 + 手写扫描，与正则实现等价）： 保留 a-z0-9 、中文（U+4E00–U+9FFF）与连字符，其余字符折叠为单个连字符， 去首尾连字符，最后做 Windows 保留名规避 |
| `public string GenerateTaxonomyListPermalink(string taxonomyName)` | method | 生成分类列表页的永久链接 |
| `public static Dictionary<string, TaxonomyConfig> FromConfigured(Flint.Core.Configuration.TaxonomyConfig? configured)` | method | 获取默认分类配置 |

### `TaxonomySortBy` (enum)

分类排序方式

| 成员 | 种类 | 说明 |
|---|---|---|
| `Name` | enum value | 按名称排序 |
| `Count` | enum value | 按数量排序 |
| `Weight` | enum value | 按权重排序 |

## Flint.Core.Site.PageTrees

### `PageBundleType` (enum)

bundle 类型（判定规则对齐 Hugo pathparser.go）

| 成员 | 种类 | 说明 |
|---|---|---|
| `Single` | enum value | 普通单页：posts/hello.md → key /posts/hello |
| `LeafBundle` | enum value | leaf bundle：posts/gallery/index.md → key /posts/gallery（同目录资源归页面所有） |
| `Branch` | enum value | branch 节点：posts/_index.md → key /posts（section/列表页） |
| `Synthesized` | enum value | 合成节点（缺失 section/home 补齐，无文件来源） |

### `PageTree` (class)

页面树 非线程安全：装配阶段单线程使用（与 Hugo 构建期写树持锁的模型一致）； 多语言扩展预留：将来 value 换成按语言维度的节点容器即可，树与遍历代码不变

| 成员 | 种类 | 说明 |
|---|---|---|
| `public int Count` | property | 节点数 |
| `public void Insert(PageTreeNode node)` | method | 插入节点；key 冲突（如同 key 的 leaf bundle 与单页）时抛异常（fail-fast） |
| `public PageTreeNode? Get(string key)` | method |  |
| `public bool Has(string key)` | method |  |
| `public bool Delete(string key)` | method | 删除单节点 |
| `public int DeletePrefix(string prefix)` | method | 删除前缀下全部节点（含该 section 自身），返回删除数。增量删除的基础 |
| `public IReadOnlyList<PageTreeNode> GetPagesInSection(string sectionKey, bool recursive = false)` | method | section 页面查询：前缀遍历 + branch 剪枝（对齐 Hugo getPagesInSection）。 非递归模式命中子 section 节点后跳过其整棵子树（只收直属页面） |
| `public PageTreeNode? LongestPrefix(string key, bool includeSelf = true)` | method | 最近祖先查找（按目录段向上）。 =true 时含 key 自身；false 时从父级开始（"页面归属 section"语义） |
| `public void Walk(PageTreeWalker walker)` | method | 声明式前缀遍历（walker 语义对齐 Hugo NodeShiftTreeWalker：剪枝跳过整棵子树） |
| `public static string NormalizeKey(string path)` | method |  |
| `public static (string Key, PageBundleType Type) KeyForContentFile(string relativePath)` | method | 由内容文件相对路径推导 (key, bundleType)： 文件名 index → leaf bundle（key=父目录）；_index → branch（key=父目录，站点根 → home=""）；其他 → Single |

### `PageTreeNode` (class)

树节点

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Key` | property | 规范化树 key（小写、前导 /、无尾 /；home 为空串） |
| `public string? Title` | property | 合成节点的显示标题（真实节点取自 Content.Metadata） |
| `public required PageBundleType BundleType` | property |  |
| `public required string SourcePath` | property | 源内容文件路径（合成节点为空串） |
| `public Models.ParsedContent? Content` | property | 解析后的内容（合成 section/home 为 null） |
| `public bool IsBranch` | property | 是否为 branch 类节点（section 查询剪枝的依据） |

### `PageTreeWalker` (class)

声明式遍历配置（语义对齐 Hugo NodeShiftTreeWalker，去掉语言维度）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required PageTree Tree` | property |  |
| `public string? Prefix` | property | 遍历起点前缀（自动规范化为带尾斜杠形式） |
| `public Func<PageTreeNode, bool>? IncludeFilter` | property | 节点过滤（作用于每个被访问的节点） |
| `public Func<string, PageTreeNode, bool>? Handle` | property | 访问节点。返回 true = 跳过该节点的整棵子树； 也可以在回调内调用 SkipPrefix 标记其他要跳过的前缀 |
| `public void SkipPrefix(string prefix)` | method | 标记跳过指定前缀的整棵子树（对齐 Hugo walker.SkipPrefix） |

### `RadixTree` (class)

紧凑基数树 插入/查询 O(k)（k=key 长度），前缀遍历按字典序，支持遍历中整子树剪枝。 语义参照 Hugo 依赖的 go-radix：节点值先于子节点访问；剪枝跳过该节点的整棵子树。 非线程安全：装配阶段单线程使用（与 Hugo 构建期写树加写锁的模型一致，锁由调用方掌握）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public int Count` | property | 树中带值的节点数 |
| `public bool Insert(string key, T value)` | method | 插入或覆盖。返回 true 表示覆盖了已有值。 空串与 "/" 等价（home 约定，对齐 Hugo cleanTreeKey） |
| `public bool TryGet(string key, out T value)` | method | 精确查询 |
| `public bool Remove(string key)` | method | 删除单节点值；返回是否删除。叶子空节点会被收缩 |
| `public void WalkPrefix(string prefix, Func<string, T, bool> handler)` | method | 前缀遍历（字典序）。handler 返回 true 表示跳过该节点的整棵子树 |

## Flint.Core.Templates

### `BuiltinTemplateFunctions` (class)

内置模板函数 提供 80+ 个常用函数，语法兼容 Hugo 模板函数； 部分依赖页面索引/资源管线的 Hugo 函数（如 emojify、resources.*）未提供——调用会报函数未定义而非静默空转

| 成员 | 种类 | 说明 |
|---|---|---|
| `public BuiltinTemplateFunctions(string baseUrl = "", ITemplateResourceProvider? resources = null, TemplateEnvironmentInfo? environment = null)` | ctor | 创建内置函数实例 |
| `public void RegisterFunctions(ScriptObject scriptObject)` | method | 注册所有内置函数到 ScriptObject |
| `public IReadOnlyList<TemplateResource> GeneratedResources` | property | 本实例产生的模板资源产物（Concat/FromString 结果），供输出阶段落盘 |

### `CachedPageListFunction` (class : PageListFunctionBase)

无参确定性集合方法（ByXxx/Reverse）的调用结果缓存：函数实例随 LazyPageList 构造创建并跨渲染共享（CWT），主题在列表/菜单/侧栏多处调 .ByDate 时 每次都重做 O(N log N) 排序——缓存后同一集合实例全构建只算一次。 结果对象为只读页面序列（LazyPageList），跨调用复用与 SharedPageLists 同一风险模型（模板对集合结果对象写键属非常规用法）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public sealed override object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |

### `FileSystemResourceProvider` (class : ITemplateResourceProvider)

文件系统资源提供者：站点 assets/ 优先，主题 assets/ 按序回退 （与 SiteBuilder.ProcessAssetsAsync 的站点优先语义一致）。 首次访问时惰性扫描并按扩展名过滤，避免全量读盘。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public FileSystemResourceProvider(string baseUrl, params string[] assetRoots)` | ctor |  |
| `public string BaseUrl` | property |  |
| `public TemplateResource? Get(string path)` | method |  |
| `public ReadOnlyMemory<byte>? ReadBytes(string path)` | method | 读原始字节（位图直通载荷；站点 assets/ 优先语义与 Get 一致） |
| `public IReadOnlyList<TemplateResource> Match(string pattern)` | method |  |
| `public IReadOnlyList<TemplateResource> ByType(string resourceType)` | method |  |

### `FlintMemberAccessStrategy` (class : DefaultMemberAccessStrategy)

带 snake_case 映射的 Fluid 成员访问策略： word_count → WordCount 。 其余名字原样委派 DefaultMemberAccessStrategy（大小写不敏感）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override MemberAccessor? GetAccessor(Type type, string name, StringComparer stringComparer)` | method | 取成员访问器：snake_case 名先归一为 PascalCase 再走默认反射查找。 无下划线的名（含已是 PascalCase 的）原样透传——默认比较器已覆盖大小写。 **封闭式策略**（R1 审计 HYG-C2 修复）：Flint 自有命名空间的模型类型只有在 FlintTemplateOptionsBuilder.RegisteredTypes 登记后才允许成员访问， 未登记返回 null（Fluid 的"未定义成员"信号，模板取空值）并记入 UnregisteredModelAccesses，构建收尾以 FLUID001 警告暴露。 封闭依据：19 个真实主题站全量构建零未... |

### `FlintTemplateOptionsBuilder` (class : TemplateOptionsBuilder)

Flint 的 Fluid 模板选项构建器：为模板可见的模型类型预生成成员访问器

### `FluidBuiltinTemplateProvider` (class : IBuiltinTemplateProvider)

Fluid 侧内置模板提供者：新站点（Fluid 原生）缺布局时的 Liquid 版兜底。 内容与 ScribanBuiltinTemplateProvider 逐条同构（对齐 Hugo embedded templates 的最小集；语义对比测试见 EngineBuiltinParityTests）： list/term 遍历 pages（词条/列表页页面集合，未设置时回落全站 regular_pages——绑定规则见 FluidTemplateRenderer 的 pages 全局变量）， taxonomy 遍历 site.regular_pages，pagination 为 Hugo 内置分页导航的 Liquid 等价（Pager 字段由 PaginatorView 对象提供）； opengraph/schema/twitter_cards/_funcs/get-page-images 为 Hugo 内置 partial 的 Liquid 等价（P3-1/P3-2）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public FluidBuiltinTemplateProvider()` | ctor |  |
| `public bool TryGetTemplate(string name, out string content)` | method |  |
| `public IReadOnlyCollection<string> Names` | property |  |

### `FluidTemplateRenderer` (class)

| 成员 | 种类 | 说明 |
|---|---|---|
| `public void RegisterShortcodesFrom(IShortcodeRegistry registry, string shortcodesDir, string origin, bool isSite)` | method |  |
| `public RenderHooks? LoadRenderHooks(string layoutsDirectory, IEnumerable<string>? themeLayoutDirectories = null)` | method |  |
| `public FluidTemplateRenderer(string templatesPath, string baseUrl = "", IBuiltinTemplateProvider? builtins = null, ITemplateResourceProvider? resources = null, params string[] themeTemplatePaths) : this(templatesPath, baseUrl, TimeProvider.System, builtins, resources, themeTemplatePaths)` | ctor | 创建 Fluid 模板渲染器 |
| `public FluidTemplateRenderer(string templatesPath, string baseUrl, TimeProvider timeProvider, IBuiltinTemplateProvider? builtins = null, ITemplateResourceProvider? resources = null, params string[] themeTemplatePaths)` | ctor | 测试专用构造：时间源可注入 |
| `public async ValueTask<string> RenderPageAsync(PageTemplateQuery query, FlintTemplateContext context, CancellationToken cancellationToken = default)` | method | 页面感知渲染（A 组查找链）：候选链解析 → 物理 .liquid 模板 / 内置兜底 → 渲染。候选链全部未命中且无内置兜底时抛 TemplateNotFoundException（SiteBuilder 据此 Skip/Error） |
| `public bool PageTemplateExists(PageTemplateQuery query)` | method | 页面感知的物理模板存在性（不含内置兜底） |
| `public async ValueTask<string> RenderAsync(string templateName, FlintTemplateContext context, CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask<string> RenderTemplateFileAsync(string filePath, FlintTemplateContext context, CancellationToken cancellationToken = default)` | method | 渲染指定模板文件（不走模板名查找链，用于 robots.txt 等非 .html 形态辅助模板）。 .liquid 文件由本渲染器渲染；其余扩展名（.html/.txt 等）不在 Fluid 职责内——路由层保证只把 .liquid 路径发到这里 |
| `public bool TemplateExists(string templateName)` | method |  |
| `public bool TemplateFileIsEmpty(string templateName)` | method | 模板文件是否为**空文件**（0 字节）。与 Scriban 侧同口径：404 这类 "空模板视为缺失"的判定用它 |
| `public IReadOnlyList<string> GetDependencies(string templateName)` | method | 模板依赖闭包（增量构建注册用）：include/render 的静态引用递归收集。 与 Scriban 侧同口径的正则近似——精确依赖以渲染期 FlintTemplateContext.RenderedDependencies 为准 |
| `public async Task<int> PrecompileTemplatesAsync(CancellationToken cancellationToken = default)` | method |  |
| `public void InvalidateMtimeCache()` | method |  |
| `public IReadOnlyList<TemplateResource> GeneratedResources` | property | 本构建内模板函数产生的资源产物（resources.Concat/Fingerprint/Sass/Build 等 P4-3/P4-4 变换结果），由 SiteBuilder 输出阶段写盘——否则模板引用的 RelPermalink 会 404。渲染期经 AmbientValues 的收集队列登记， InvalidateMtimeCache（构建入口）清空 |
| `public IReadOnlyList<string> DrainTemplateErrors()` | method | 模板 errorf 记录的错误：Fluid 侧无 errorf 函数（Phase 4 函数平面），恒空 |

### `GoDateFormat` (class)

Go 用"参考时间"（ Mon Jan 2 15:04:05 MST 2006 ）表示日期布局，.NET 用占位符。 两者是确定性映射（表驱动，无歧义），但**运行期**才拿到布局串的场景（Hugo 的 time.Format LAYOUT VALUE 常把布局放在 site.Params.dateFormat 之类的 表达式里）无法靠迁移期转换覆盖——故转换落在引擎侧，迁移器只做同一张表的调用方。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public const string ZoneAbbrevMarker = "###TZ###"` | field | 时区缩写的占位标记：.NET 的自定义格式串**没有**时区缩写（只有 zzz 数字偏移）， 而 Go 的 MST 输出本地时区缩写。故先换成这个标记，格式化后在 FormatHugoDate 里替换为真实缩写（UTC / +0800 这类） |
| `public const string Z0700Marker = "###GOZISOTIME###"` | field | Go 的 Z0700 占位标记：UTC 时输出字面 Z 、非 UTC 输出无冒号偏移 （探针：blog-awesome 的 2006-01-02T15:04:05Z0700 → 2026-03-10T00:00:00Z ）。 |
| `public static string Convert(string goLayout)` | method | 转换 Go 布局串为 .NET 格式串（结果按布局串缓存： 表内 ~50 个 token 逐次 string.Replace 纯重复，站点实际 layout 只有几个） |
| `public static bool LooksLikeGoLayout(string s)` | method | 是否像 Go 布局串（含 2006/15:04 等特征） |

### `HtmlAttributeEncoder` (class)

HTML 属性值编码： &lt; &gt; &amp; " ' 五字符实体化。 用于引擎拼接的 src/srcset/sizes/alt/class/data-* 等属性位（B0.4）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static string Encode(string? value)` | method | 属性值编码（null/空串返回空串） |

### `HugoInfoView` (class)

Hugo 常量信息视图（ hugo.Version / hugo.IsProduction 等）： Scriban 侧有完整的 hugo 对象（EngineCapabilityTests 门禁），Fluid 侧 2026-10-21 补入——主题模板写 hugo.IsProduction 得空是静默失败

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static HugoInfoView Instance` | property | 共享单例（值全部编译期常量） |
| `public string Version` | property | Hugo 兼容版本号（Flint 声明兼容的 Hugo 版本；与 Scriban 侧 TemplateEnvironmentInfo.Default.Version 同步——2026-11-19 前本处停在 0.146.0 而 Scriban 侧 0.166.0，双引擎版本声明不一致） |
| `public bool IsProduction` | property | 是否生产环境（Flint build 命令恒 true；serve 为 false） |
| `public bool IsServer` | property | 是否开发服务器（Flint build 命令恒 false；serve 为 true） |
| `public string Environment` | property | 环境名称 |

### `IBuiltinTemplateProvider` (interface)

内置模板提供者：按逻辑名取内置模板内容（无物理文件）。 Scriban 与 Fluid 各一套实现，查找方（渲染器/router）不直接依赖具体引擎类

| 成员 | 种类 | 说明 |
|---|---|---|
| `bool TryGetTemplate(string name, out string content)` | method | 取内置模板内容；不存在返回 false |
| `IReadOnlyCollection<string> Names` | property | 全部内置模板名（诊断/测试用） |

### `IRenderHookRenderer` (interface)

render hook 渲染器：从 layouts/_markup/ 探测并装配链接/图片/标题/ 代码块钩子。默认实现（TemplateEngineRouter）按扩展名分发 （.liquid 优先于 .html）

| 成员 | 种类 | 说明 |
|---|---|---|
| `RenderHooks? LoadRenderHooks(string layoutsDirectory, IEnumerable<string>? themeLayoutDirectories = null)` | method | 加载 render hooks；无任何钩子目录/模板时返回 null（走 Markdig 默认渲染） |

### `IShortcodeRenderer` (interface)

短代码渲染器：把站点/主题短代码目录注册进短代码注册表。 默认实现（TemplateEngineRouter）按扩展名分发；内置短代码 （figure/highlight/ref/relref 等）是 C# 实现，与引擎无关

| 成员 | 种类 | 说明 |
|---|---|---|
| `void RegisterShortcodesFrom(IShortcodeRegistry registry, string shortcodesDir, string origin, bool isSite)` | method | 从短代码目录注册全部短代码。站点目录优先（站点覆盖主题同名）， 同目录内 .liquid 覆盖 .html （新站点主力形态） |

### `ITemplateResourceProvider` (interface)

模板资源提供者（同步 IO，供 Scriban 函数直接调用）

| 成员 | 种类 | 说明 |
|---|---|---|
| `TemplateResource? Get(string path)` | method | 按路径取资源（相对 assets/，如 "css/main.css"）；不存在返回 null |
| `ReadOnlyMemory<byte>? ReadBytes(string path)` | method | 按路径读**原始字节**（位图图像操作的直通载荷）；不存在返回 null |
| `IReadOnlyList<TemplateResource> Match(string pattern)` | method | glob 匹配（Hugo resources.Match 语义，支持 ** 与 *） |
| `IReadOnlyList<TemplateResource> ByType(string resourceType)` | method | 按资源类型列出（css/js/image/...） |
| `string BaseUrl` | property | 站点基址（用于 Permalink） |

### `IndexerMemberAccessor` (class : MemberAccessor)

C# 索引器的成员访问适配（ site.menus.main / site.taxonomies.categories ）： Fluid 的成员语法不走 C# 索引器，MenuCollection/TaxonomyCollection 经 MemberAccessStrategy.Register(Type, MemberAccessor) 注册本访问器后， 任意成员名路由到索引器——缺失键返回空集合，与 Scriban 侧 ScriptObject 键查找同语义（2026-10-19 P2-7 产物对比实证：未注册时菜单/taxonomy 在 Liquid 路径整体取空）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public IndexerMemberAccessor(Func<object, string, object?> lookup)` | ctor |  |
| `public override ValueTask<FluidValue> GetAsync(object obj, string name, TemplateContext context)` | method |  |

### `PageListFunctionBase` (class : IScriptCustomFunction)

集合方法基类：统一的 IScriptCustomFunction 样板

| 成员 | 种类 | 说明 |
|---|---|---|
| `public abstract object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |
| `public ValueTask<object?> InvokeAsync(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |
| `public int RequiredParameterCount` | property |  |
| `public virtual int ParameterCount` | property |  |
| `public ScriptVarParamKind VarParamKind` | property |  |
| `public Type ReturnType` | property |  |
| `public ScriptParameterInfo GetParameterInfo(int index)` | method |  |
| `public ScriptParameterInfo ReturnParameterInfo` | property |  |

### `PageMarkupFunction` (class : Scriban.Runtime.IScriptCustomFunction)

.Markup FORMAT （Hugo v0.146+）：按输出格式返回**内容渲染作用域**。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |
| `public ValueTask<object?> InvokeAsync(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |
| `public int RequiredParameterCount` | property |  |
| `public int ParameterCount` | property |  |
| `public Scriban.Runtime.ScriptVarParamKind VarParamKind` | property |  |
| `public Type ReturnType` | property |  |
| `public Scriban.Runtime.ScriptParameterInfo GetParameterInfo(int index)` | method |  |
| `public Scriban.Runtime.ScriptParameterInfo ReturnParameterInfo` | property |  |

### `PageResourcesObject` (class : ScriptArray)

页面资源集合（Hugo .Resources）：派生自 ScriptArray 以便模板 直接迭代/计数，同时暴露 ByType/Get/Match/GetMatch 方法。 元素可能是 bundle 资源对象（ScriptObject）或路径字符串，此处统一按名称查询。 **必须派生自 ScriptArray 而非 ScriptObject**：Hugo 的资源方法可链式调用 （`(.Resources.ByType "image").GetMatch "x*"`），即筛选结果仍是带方法的集合。 派生自 ScriptObject 时经变量中转会丢失方法（实测 PaperMod get-page-images.html 报 "The function `$resources.getmatch` was not found"）； ScriptArray 子类经变量中转仍保留注册成员（实测验证）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public PageResourcesObject(IReadOnlyList<object>? items)` | ctor |  |
| `public override bool TryGetValue(Scriban.TemplateContext? context, Scriban.Parsing.SourceSpan span, string member, out object? value)` | method | 方法成员查找（大小写不敏感：Hugo 写 .GetMatch，转换器产出 .getmatch） |

### `PageStoreObject` (class : ScriptObject, IFlintNonDataObject)

页面级可变暂存（Hugo .Scratch / .Store）。 以 ScriptObject 派生便于模板用 store.key 直接取值。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public PageStoreObject()` | ctor |  |
| `public void Set(string key, object? value)` | method | Set KEY VALUE：覆盖写入 |
| `public object? Get(string key)` | method | Get KEY：取值，缺失返回 null（或空对象，见上） |
| `public object? AddValue(string key, object? value)` | method | Add KEY VALUE：序列追加 / 数值累加 / 字符串拼接（Hugo 语义）。 实测主题用法： $.Scratch.Add "index" (dict ...) （序列追加） |
| `public void Delete(string key)` | method | Delete KEY |
| `public void SetInMap(string map, string key, object? value)` | method | SetInMap MAP KEY VALUE：嵌套映射写入。 **Hugo Scratch 语义（v0.166 源码）**：Scratch 只有一张 `Values` 表， `SetInMap` 取出该键现有值、断言为 `map[string]any` 后把 mapKey 写进去 （不存在或类型不符则新建 map 整体替换）。即 **Set 与 SetInMap 是同一张表**。 此前 Flint 分置 _values/_maps 两张表且 Get 优先 _values：主题惯用写法 「先 `set "this" dict` 初始化、再 `setinmap "this" "script"... |
| `public void DeleteInMap(string map, string key)` | method | DeleteInMap MAP KEY：从统一视图里的 map 值中删键（Hugo 语义）。 先查 _values 内的 map 值（SetInMap 的现行写入位置），再退回 _maps 历史表 |
| `public ScriptArray GetSortedMapValues(string map)` | method | GetSortedMapValues MAP：按 key 排序的值列表（Hugo 语义）。 读统一视图：_values 内的 map 值优先，_maps 历史表兜底 |
| `public new ScriptArray Values` | property | Values：按 key 排序的全部值（Hugo .Store.Values） |
| `public override bool TryGetValue(Scriban.TemplateContext? context, Scriban.Parsing.SourceSpan span, string member, out object? value)` | method | 模板直接取键（store.foo）：先查暂存，再查映射 |

### `PageTemplateCandidates` (class)

页面模板候选链生成器（纯函数，无 IO；AOT 安全）。 输出顺序即查找优先级：靠前 = 更具体。每级内由 TemplateLookup.ResolveLayered 按"站点 → 主题"根序解析，同根内根形态优先于 _default 形态。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static IReadOnlyList<TemplateCandidate> Build(PageTemplateQuery query)` | method | 构造候选链。kind 未知时按 page 处理（宽容：不抛异常，退化为最泛链）。 |

### `PageTemplateQuery` (record)

页面模板查询：页面感知候选链的输入（全部为页面自身特征，无外部状态）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Kind` | property | 页面 kind：home / page / section / taxonomy / term |
| `public string? Layout` | property | front matter layout （优先提示，非强制） |
| `public string? DeclaredType` | property | front matter 显式声明的 type（未声明为 null）。不传 kind 名替代—— Hugo 的 type 维度只认显式声明或根 section 名，见 EffectiveType |
| `public string? Section` | property | 页面所属 section（一级路径段） |
| `public string? Taxonomy` | property | taxonomy 名（taxonomy/term 页专用，如 categories） |
| `public string OutputFormat` | property | 输出格式名（html / rss / json）。非 html 时全部候选名带 .{format} 后缀（物理文件 {name}.{format}.html ）—— 对齐 Hugo 输出格式变体模板，且不回退 html 主形态（格式互不替代） |
| `public string? EffectiveType` | property | 生效 type：显式声明优先，其次根 section 名，最后 null（不产出 type 级候选）。 对齐 Hugo：type 总有值（默认 section 名），但根级页面的 section 为空， 此时不产出该级以免噪音候选 |

### `PagesByDateFunction` (class : CachedPageListFunction)

按日期升序（Hugo ByDate：旧→新，要新在前用 .Reverse）

### `PagesByLastmodFunction` (class : CachedPageListFunction)

按最后修改升序（Hugo ByLastmod：旧→新，要新在前用 .Reverse）

### `PagesByLengthFunction` (class : CachedPageListFunction)

按内容长度降序（Hugo ByLength）

### `PagesByParamFunction` (class : PageListFunctionBase)

按指定参数排序（Hugo ByParam NAME）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override int ParameterCount` | property |  |
| `public override object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |

### `PagesByTitleFunction` (class : CachedPageListFunction)

按标题（忽略大小写、数字感知，Hugo 语义）

### `PagesByWeightFunction` (class : CachedPageListFunction)

按权重升序（Hugo ByWeight）；等权重按**日期降序**破平（探针 v0.166： 等权 Jan/Feb/Mar → [c][b][a]），再按标题——techdoc 的菜单树遍历靠此定 Prev/Next

### `PagesGroupByDateFunction` (class : PageListFunctionBase)

按日期分组（Hugo GroupByDate FORMAT）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override int ParameterCount` | property |  |
| `public override object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |

### `PagesGroupByFunction` (class : PageListFunctionBase)

分组（Hugo GroupBy KEY）：返回 [{Key, Pages}]，按 key 排序

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override int ParameterCount` | property |  |
| `public override object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |

### `PagesIndexOfFunction` (class : PageListFunctionBase)

索引查找（Hugo IndexOf）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override int ParameterCount` | property |  |
| `public override object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |

### `PagesLimitFunction` (class : PageListFunctionBase)

取前 N（Hugo Limit N）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override int ParameterCount` | property |  |
| `public override object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |

### `PagesNextPrevFunction` (class : PageListFunctionBase)

取指定页在序列中的下/上一项（Hugo Next/Prev）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override int ParameterCount` | property |  |
| `public override object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |

### `PagesRelatedFunction` (class : PageListFunctionBase)

相关内容（Hugo .Related）：按默认关键词算法打分—— keywords(100) / date(100，同日满分) / tags(80) / categories(80)。 对齐 Hugo 官方默认配置；得分 > 0 才入选，按分数降序

| 成员 | 种类 | 说明 |
|---|---|---|
| `public override int ParameterCount` | property |  |
| `public override object? Invoke(Scriban.TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)` | method |  |

### `PagesReverseFunction` (class : CachedPageListFunction)

反转顺序（Hugo Reverse）

### `ReadingTimeView` (class)

page.reading_time 的 Liquid 视图。Fluid 3 的 FluidValue.Create 会把 TimeSpan 硬转换为 DateTimeValue （纪元 + 时长， 探针实证），使 page.reading_time.total_minutes 在转换后的 DateTimeOffset 上取空。经 PageContext.ReadingTime 的注册访问器 返回本视图，暴露 TotalMinutes（Flint 口径）与 Minutes（Hugo .ReadingTime.Minutes 口径）双形态； ToString 保持 TimeSpan 字符串形态（"00:01:00"）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public ReadingTimeView(TimeSpan value)` | ctor |  |
| `public double TotalMinutes` | property | 总分钟数（Flint 的 reading_time.total_minutes 口径） |
| `public int Minutes` | property | 整分钟数（Hugo 的 .ReadingTime.Minutes 口径，向下取整） |
| `public override string ToString()` | method | TimeSpan 字符串形态（与 Scriban 侧 {{ page.reading_time }} 一致） |

### `RenderDependencyTracker` (class)

渲染期依赖收集：单个页面渲染过程中实际接触的依赖键集合。 键的形态：模板/部分的实际物理路径；站点数据访问为 data:site.&lt;member&gt; 。 存放于 Scriban TemplateContext.Tags（官方 per-render 挂载点），随上下文生命周期结束。 拦截点均为 Scriban 公开 API（ScriptObject.TryGetValue 虚方法覆写 + ITemplateLoader）， 不依赖 fork 模板引擎（清单"明确不做"边界内）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public const string SourceKey = "__flint_source"` | field | Tags 键：当前渲染的页面源文件路径 |
| `public const string DepsKey = "__flint_deps"` | field | Tags 键：依赖键集合（HashSet&lt;string&gt;） |
| `public const string DataPrefix = "data:"` | field | 站点数据依赖键前缀 |
| `public static void Initialize(TemplateContext context, string? pageSourcePath)` | method | 初始化渲染上下文的依赖收集（CreateScribanContext 时调用） |
| `public static void Track(TemplateContext context, string key)` | method | 记录一个依赖键（include 路径 / data 键） |
| `public static IReadOnlySet<string> Extract(TemplateContext context)` | method | 提取本次渲染收集到的依赖键；无快照时返回空集 |

### `ResourcesFilterFunction` (class : Scriban.Runtime.IScriptCustomFunction)

资源查询函数（IScriptCustomFunction，AOT 安全）

| 成员 | 种类 | 说明 |
|---|---|---|
| `public object? Invoke(Scriban.TemplateContext context, Scriban.Syntax.ScriptNode? callerContext, ScriptArray arguments, Scriban.Syntax.ScriptBlockStatement? blockStatement)` | method |  |
| `public ValueTask<object?> InvokeAsync(Scriban.TemplateContext context, Scriban.Syntax.ScriptNode? callerContext, ScriptArray arguments, Scriban.Syntax.ScriptBlockStatement? blockStatement)` | method |  |
| `public int RequiredParameterCount` | property |  |
| `public int ParameterCount` | property |  |
| `public ScriptVarParamKind VarParamKind` | property |  |
| `public Type ReturnType` | property |  |
| `public ScriptParameterInfo GetParameterInfo(int index)` | method |  |
| `public ScriptParameterInfo ReturnParameterInfo` | property |  |

### `ResourcesOp` (enum)

资源查询操作

| 成员 | 种类 | 说明 |
|---|---|---|
| `ByType` | enum value |  |
| `Get` | enum value |  |
| `Match` | enum value |  |
| `GetMatch` | enum value |  |

### `SafeString` (record)

显式安全字符串（SafeString）：由 safeHTML / safe_html / safeJS 等过滤器返回，表示"这段内容已可信，按原始 HTML 输出"。ToString 返回原文， 模板引擎按普通字符串输出；类型本身是严格转义模式（security.autoEscapeTemplates） 的判定依据（B0.4 第 2 项）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `(string Value)` | primary ctor |  |
| `public override string ToString()` | method |  |

### `ScribanBuiltinTemplateProvider` (class : IBuiltinTemplateProvider)

Scriban 侧内置模板提供者（P2-1）：包住现有 ScribanTemplateRenderer.BuiltinTemplates（Hugo embedded templates 的 Scriban 等价）。内容字典仍是单一事实源，本类只做接口适配—— FileTemplateLoader 与渲染器经本提供者取内置模板，不再直接依赖渲染器类的 静态字典

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static ScribanBuiltinTemplateProvider Default` | property | 共享单例（内置内容静态不可变，全部实例等价） |
| `public bool TryGetTemplate(string name, out string content)` | method |  |
| `public IReadOnlyCollection<string> Names` | property |  |

### `ScribanTemplateRenderer` (class)

| 成员 | 种类 | 说明 |
|---|---|---|
| `public void RegisterShortcodesFrom(IShortcodeRegistry registry, string shortcodesDir, string origin, bool isSite)` | method |  |
| `public RenderHooks? LoadRenderHooks(string layoutsDirectory, IEnumerable<string>? themeLayoutDirectories = null)` | method |  |
| `public ScribanTemplateRenderer(string templatesPath, string baseUrl = "", params string[] themeTemplatePaths)` | ctor | 创建 Scriban 模板渲染器 |
| `public ScribanTemplateRenderer(string templatesPath, string baseUrl, TemplateEnvironmentInfo environment, ITemplateResourceProvider? resources, params string[] themeTemplatePaths)` | ctor | 完整构造：接入模板资源提供者与环境信息（resources.*/css.*/hugo.* 命名空间）。 构建入口用此重载；未提供时对应命名空间注册为空对象（模板访问得 null 而非崩溃） |
| `public IReadOnlyList<TemplateResource> GeneratedResources` | property | 本构建内模板函数产生的资源产物（resources.Concat/FromString/Fingerprint 结果）， 由 SiteBuilder 输出阶段写盘——否则模板引用的 RelPermalink 会 404 |
| `public IReadOnlyList<string> DrainTemplateErrors()` | method | 模板 errorf 记录的错误（Hugo 语义：记录后继续渲染，页面照常产出， 构建结束按错误计数判失败）。SiteBuilder 在构建收尾时取走并计入 BuildResult.Errors |
| `public ScribanTemplateRenderer(string templatesPath, string baseUrl, TimeProvider timeProvider, params string[] themeTemplatePaths)` | ctor | 测试专用构造：时间源可注入。当前仓库内无测试使用，但作为明确标注的 可测试性 seam 保留——供需要确定性时间的单元测试与外部消费者使用， 不因"当前零调用"判定为无价值而删除（2026-11-21 复查更正） |
| `public async Task<int> PrecompileTemplatesAsync(CancellationToken cancellationToken = default)` | method | 预编译所有模板（可选优化） |
| `public async ValueTask<string> RenderPageAsync(PageTemplateQuery query, FlintTemplateContext context, CancellationToken cancellationToken = default)` | method | 页面感知渲染（A 组查找链）：候选链解析 → 物理模板 / 内置兜底 → 渲染。 候选链未命中且无内置兜底时抛 TemplateNotFoundException（SiteBuilder 据此 在 Skip 模式跳页、Error 模式 fail-fast）。 |
| `public bool PageTemplateExists(PageTemplateQuery query)` | method | 页面感知的物理模板存在性（不含内置兜底） |
| `public async ValueTask<string> RenderTemplateFileAsync(string filePath, FlintTemplateContext context, CancellationToken cancellationToken = default)` | method |  |
| `public async ValueTask<string> RenderAsync(string templateName, FlintTemplateContext context, CancellationToken cancellationToken = default)` | method |  |
| `public string? RenderHookTemplate(string hookTemplateName, IReadOnlyDictionary<string, object> vars)` | method | 渲染 hook 模板（render-link/image/heading）：上下文为简单键值对， 无页面/站点对象（对齐 Hugo render hooks 的最小变量集）。 同步执行——Markdig 渲染管线是同步的；模板不存在返回 null |
| `public bool TemplateFileIsEmpty(string templateName)` | method | 模板文件是否为**空文件**（0 字节）。用于 404 这类"空模板即视为缺失"的判定： Hugo v0.166 实测空的 404 模板不产出 404.html，而空的 single/partial 都是合法模板 （主题普遍用空 hook 文件）——故不能在模板扫描里一刀切跳过空文件 |
| `public bool TemplateExists(string templateName)` | method |  |
| `public IReadOnlyList<string> GetDependencies(string templateName)` | method |  |
| `public void ClearCache()` | method | 清除模板缓存 |
| `public void InvalidateMtimeCache()` | method | 清空 mtime 短窗缓存：由构建入口（BuildAsync/IncrementalBuildAsync）调用， 保证"每次构建都能看到最新模板"契约不被 TTL 延迟破坏——缓存只在 单次构建内部生效（构建内多页渲染共享首轮 stat）。 同步失效模板查找器的描述符缓存（构建内模板文件可能增删） |

### `StoreFunction` (class : Scriban.Runtime.IScriptCustomFunction)

Store API 的模板函数包装：单一实现按 op 分发（减少 8 个样板类）。 IScriptCustomFunction 形式——不经反射绑定，AOT 安全

| 成员 | 种类 | 说明 |
|---|---|---|
| `public object? Invoke(Scriban.TemplateContext context, Scriban.Syntax.ScriptNode? callerContext, Scriban.Runtime.ScriptArray arguments, Scriban.Syntax.ScriptBlockStatement? blockStatement)` | method |  |
| `public ValueTask<object?> InvokeAsync(Scriban.TemplateContext context, Scriban.Syntax.ScriptNode? callerContext, Scriban.Runtime.ScriptArray arguments, Scriban.Syntax.ScriptBlockStatement? blockStatement)` | method |  |
| `public int RequiredParameterCount` | property |  |
| `public int ParameterCount` | property |  |
| `public Scriban.Runtime.ScriptVarParamKind VarParamKind` | property |  |
| `public Type ReturnType` | property |  |
| `public Scriban.Runtime.ScriptParameterInfo GetParameterInfo(int index)` | method |  |
| `public Scriban.Runtime.ScriptParameterInfo ReturnParameterInfo` | property |  |

### `StoreOp` (enum)

Store 操作类型

| 成员 | 种类 | 说明 |
|---|---|---|
| `Set` | enum value |  |
| `Get` | enum value |  |
| `Add` | enum value |  |
| `Delete` | enum value |  |
| `SetInMap` | enum value |  |
| `DeleteInMap` | enum value |  |
| `GetSortedMapValues` | enum value |  |
| `Values` | enum value |  |

### `TemplateAssetTransforms` (class)

资产变换服务：css/js 编译打包压缩与资源派生（指纹/拼接/构造）。 全部静态无状态；外部 Sass CLI 调用与 EsmBundler 均为进程级纯函数

| 成员 | 种类 | 说明 |
|---|---|---|
| `public static string MinifyCss(string css)` | method | CSS 压缩（直接内联实现，无 Scriban 依赖——2026-10-21 抽离） |
| `public static string MinifyJs(string js)` | method | JS 压缩（委派 BuiltinTemplateFunctions——实现含 StripJsLineComments 等复杂辅助方法，搬移风险大于收益；签名干净不涉及 Scriban 类型） |
| `public static TemplateResource BuildCss(TemplateResource resource, bool minify)` | method | css.Build 核心：资源内容可选压缩（@import 内联由 AssetPipeline 负责） |
| `public static TemplateResource CompileSass(TemplateResource resource, string baseUrl, string? targetPath = null, string? varsPrelude = null)` | method | css.Sass/toCSS 核心：SCSS/Sass 经外部 Dart Sass CLI 编译（找不到 sass 或编译失败时回退内容直通，差异登记）；产物名按 targetPath 或缺省 同目录 .css。vars 仅 Scriban 侧可表达（ScriptObject 键值映射）； **Liquid 侧用 varsPrelude**——SCSS 变量定义前导文本（如 "$primary: #333;" ），编译前拼接到源前，覆盖同一用例且 Liquid 原生可表达。Scriban 侧调用时先把 ScriptObject vars 转为 varsPrelude 文本再传入（2026... |
| `public static TemplateResource BuildJs(string name, string content, string baseUrl, string? entryPath = null, string? targetPath = null, bool minify = false, bool esmOutput = false, string? paramsJson = null)` | method | js.Build 核心：ES module 打包（EsmBundler）+ TypeScript 入口扩展名改写 （.ts → .js）+ 可选 MinifyJs；targetPath 决定产物名。Flint 无 esbuild， 打包为轻量 import 解析拼接（语义同 Scriban 侧 js.Build） |
| `public static TemplateResource Fingerprint(TemplateResource resource, string algorithm = "sha256")` | method | resources.Fingerprint 核心：内容哈希进文件名（theme.css → theme.abcdef12.css） |
| `public static TemplateResource Concat(string target, IReadOnlyList<TemplateResource> resources, string baseUrl)` | method | resources.Concat 核心：多资源内容拼接为新资源（target 为产物名）。 Hugo 的 Concat [TARGET] RESOURCES... 参数序由调用方解析 |
| `public static TemplateResource Copy(TemplateResource resource, string target, string baseUrl)` | method | resources.Copy 核心：改名资源（内容不变） |
| `public static TemplateResource FromString(string name, string content, string baseUrl)` | method | resources.FromString 核心：虚拟资源构造（内容内联） |
| `public static TemplateResource? TransformImage(TemplateResource resource, string opName, string? spec, string baseUrl, Func<string, ReadOnlyMemory<byte>?>? readBytes)` | method | 图像几何变换（resize/fit/fill/crop）：真像素处理，产物内容指纹命名。 语义： resize / fit 等比缩放（单维按比例，两维 contain 框内）； fill cover（等比覆盖 + 居中裁剪到精确两维，缺维按原比例补齐）； crop 从原图中心裁出目标比例的最大矩形（不放大不缩小）。 spec： "300x200" / "300x" / "x200" ，尾部可带格式 token （ "300x200 webp" ，webp/png/jpg/gif）。SVG 等文本图像返回 null |
| `public static (int Width, int Height)? ProbeImageSize(TemplateResource resource, Func<string, ReadOnlyMemory<byte>?>? readBytes)` | method | 探测图像尺寸（白名单内位图；文本图像/不可识别返回 null）——srcset 过滤器用它滤掉不小于原宽的档位 |

### `TemplateCandidate` (record struct)

候选级：一个逻辑模板名 + 是否允许 _default/ 兜底形态。 裸名会由 PageTemplateCandidates.Build 展开成 _default/{name} （在前）+ {name} （在后）两级， 与 Hugo v0.166 的实测顺序一致；级内仍先探直接形态再探兜底形态 （对 _default/{name} 级而言，兜底形态 _default/_default/{name} 不存在， 属无害空探）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `(string Name, bool AllowDefaultForm = true)` | primary ctor |  |

### `TemplateDescriptor` (record)

模板描述符：一个物理模板文件的匹配能力描述 （kind 匹配器 / 输出格式 / 所在根序 / 相对路径）

| 成员 | 种类 | 说明 |
|---|---|---|
| `(string LogicalName, string PhysicalPath, string? Kind, string? OutputFormat, int RootOrder, string RelativePath, string MatchName)` | primary ctor |  |

### `TemplateEnginePolicy` (enum)

模板引擎策略（FLUID-MIGRATION-PLAN §一.3 引擎路由规则）： Auto：双轨路由—— .liquid 模板与 Fluid 原生站点的内置 回退模板走 Fluid；Hugo 主题 .html 模板、ThemeMigrator 产物、Scriban 内置模板走 Scriban（默认值，现有站点行为不变） Fluid：全站 Fluid（实验模式：新站点整体用 Liquid） Scriban：全站 Scriban（兼容模式：Hugo 主题站点显式声明）

| 成员 | 种类 | 说明 |
|---|---|---|
| `Auto` | enum value | 双轨路由（默认）：按模板物理扩展名 + 内置模板提供者路由 |
| `Fluid` | enum value | 全站 Fluid（实验模式） |
| `Scriban` | enum value | 全站 Scriban（兼容模式） |

### `TemplateEngineRouter` (class)

| 成员 | 种类 | 说明 |
|---|---|---|
| `public void RegisterShortcodesFrom(IShortcodeRegistry registry, string shortcodesDir, string origin, bool isSite)` | method |  |
| `public RenderHooks? LoadRenderHooks(string layoutsDirectory, IEnumerable<string>? themeLayoutDirectories = null)` | method |  |
| `public TemplateEngineRouter(FluidTemplateRenderer fluidRenderer, ScribanTemplateRenderer scribanRenderer, TemplateEnginePolicy policy) : this(fluidRenderer, () => scribanRenderer, policy)` | ctor |  |
| `public TemplateEngineRouter(FluidTemplateRenderer fluidRenderer, Func<ScribanTemplateRenderer> scribanRendererFactory, TemplateEnginePolicy policy)` | ctor | 工厂构造（P2-4）：Scriban 渲染器延迟到首次需要时构造—— 纯 Fluid 站点构建不加载 Scriban 程序集 |
| `public static TemplateEnginePolicy ParsePolicy(string? engine)` | method | 从配置字符串解析策略（无法识别按 auto——现有站点行为不变） |
| `public TemplateEnginePolicy Policy` | property | 当前策略（内容管线的短代码/render hook 扩展名分发据此判定） |
| `public bool AllowsFluidContent` | property | Fluid 内容渲染是否启用（短代码/render hook 的 .liquid 分发开关）： Scriban 兼容模式下内容管线整体走 Scriban，不认 .liquid 短代码 |
| `public FluidTemplateRenderer FluidRenderer` | property | Fluid 渲染器（内容管线渲染 .liquid 短代码/hook 用；共享缓存） |
| `public ScribanTemplateRenderer ScribanRenderer` | property | Scriban 渲染器（懒构造；P2-4）。纯 Fluid 站点不触碰本属性即不构造。 翻译表回填经 SetTranslations（不触发构造） |
| `public bool IsScribanConstructed` | property | Scriban 渲染器是否已构造（依赖判定的零 IO 优化据此决定是否可用） |
| `public void SetTranslations(IReadOnlyDictionary<string, string>? translations)` | method | 翻译表回填（render hook 的 i18n 用）：预存不触发构造—— 纯 Fluid 站点无 .html hook，翻译表用不上；Scriban 路径首次构造时应用 |
| `public static TemplateEnginePolicy ParsePolicy(SiteConfig config)` | method | 从站点配置解析策略 |
| `public ValueTask<string> RenderPageAsync(PageTemplateQuery query, TemplateContext context, CancellationToken cancellationToken = default)` | method |  |
| `public bool PageTemplateExists(PageTemplateQuery query)` | method |  |
| `public ValueTask<string> RenderAsync(string templateName, TemplateContext context, CancellationToken cancellationToken = default)` | method |  |
| `public ValueTask<string> RenderTemplateFileAsync(string filePath, TemplateContext context, CancellationToken cancellationToken = default)` | method |  |
| `public bool TemplateExists(string templateName)` | method |  |
| `public bool TemplateFileIsEmpty(string templateName)` | method |  |
| `public IReadOnlyList<string> GetDependencies(string templateName)` | method |  |
| `public async Task<int> PrecompileTemplatesAsync(CancellationToken cancellationToken = default)` | method |  |
| `public void InvalidateMtimeCache()` | method |  |
| `public IReadOnlyList<TemplateResource> GeneratedResources` | property |  |
| `public IReadOnlyList<string> DrainTemplateErrors()` | method |  |

### `TemplateEnvironmentInfo` (record)

模板环境信息（hugo.* 对象的取值来源）。 由构建入口按运行配置构造；未提供时用 Default（生产语义）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string Version` | property | Hugo 兼容版本号（主题常做 min_version 校验） |
| `public string Environment` | property | 环境名：production / development |
| `public bool IsExtended` | property | 是否 extended 构建（主题据此决定是否可用 Sass） |
| `public bool IsMultilingual` | property | 是否多语言站点 |
| `public bool IsMultihost` | property | 是否多主机部署 |
| `public string WorkingDir` | property | 工作目录 |
| `public IReadOnlyDictionary<string, object> Data` | property | 站点数据（hugo.Data） |
| `public static TemplateEnvironmentInfo Default` | property | 默认实例（生产环境语义） |

### `TemplateLookup` (class)

模板加权查找器：扫描全部根目录（站点优先、主题按序）的模板文件， 按 (请求名, 输出格式) 解析为描述符，加权取最优。 加权规则（分高者胜；对齐 Hugo 的相对量级）： - 逻辑名精确匹配：+10 - 输出格式精确匹配：+4 - 根序越前越高（站点根 100，主题依次递减） - 同分并列：站点根优先 → 路径字典序 物理文件布局约定（与 ResolveTemplatePath 一致）：{root}/{name}[.html]、 {root}/_default/{name}[.html]；{name}.{format}.html 视为输出格式变体。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public TemplateLookup(string siteTemplatesPath, params string[] themeTemplatePaths) : this(siteTemplatesPath, "html", themeTemplatePaths)` | ctor |  |
| `public static TemplateLookup Create(string siteTemplatesPath, string templateExtension, string[] themeTemplatePaths)` | method | 自定义扩展名的查找器（Fluid 路径用 liquid ）。**静态工厂而非构造函数 重载**——曾用 (string, string, params string[]) 重载，与既有 (string, params string[]) 构成重载冲突：单主题路径的调用点 new TemplateLookup(site, theme) 被绑到新重载，theme 路径被 当成扩展名（2026-10-19 全量单测 16 红实证） |
| `public void Invalidate()` | method | 清空描述符缓存与派生路径索引（构建边界由渲染器调用） |
| `public bool IsKnownTemplatePath(string fullPath)` | method | 已知模板物理路径集（全路径形态）：供渲染期依赖登记做**零 IO** 判定， 替代逐依赖 File.Exists stat（watch 模式每页 N 次磁盘探测）。 "构建内模板文件集不变"与本类描述符缓存同一安全假设；调用方对 miss 结果自行决定是否回退 File.Exists（兜住构建开始后新增的模板） |
| `public string? ResolveLayered(IReadOnlyList<TemplateCandidate> levels)` | method | 分层解析（页面感知候选链，A 组核心）：按候选级顺序逐级探测， 级内先站点根再各主题根，同根内根形态（ {root}/{name}.html ） 优先于 _default 兜底形态（ {root}/_default/{name}.html ）。 与 Resolve 的判据方向相反，这是刻意的： - Resolve 用于 partial / render hook / 视图等**无页面上下文**场景， 此时根序优先正确（站点 partial 覆盖主题 partial）。 - 本方法用于**页面布局**查找：候选级顺序（路径具体度）是第一判据， 根序是第二判据——对齐 Hugo "dista... |
| `public string? ResolveExact(string relativeName)` | method | 精确相对路径解析（视图查找用，C4）：只返回 MatchName 与请求逐字相等的 描述符（不模糊文件名段匹配），且必须是 html 主形态（排除 .json 等变体）。 多根时根序在前者优先，同根并列取路径字典序。 与 Resolve 的区别：Resolve 允许"文件名段"命中（请求 "summary" 可命中 _views/summary.html）——视图查找需要 Huge 的目录语义（目录必须匹配 页面路径），故用本方法。 |
| `public string? Resolve(string requestName, string rootPath)` | method | 加权查找：返回最优匹配的物理路径；无匹配返回 null。 requestName 支持 "{kind/layout 名}" 与 "{名}.{输出格式}"（如 single.json）两种形态 |
| `public IReadOnlyList<TemplateDescriptor> DescribeAll()` | method | 枚举全部描述符（诊断/对比用）。仓库内当前无调用方， 但作为 public 诊断 API 保留——供模板诊断/对比工具与外部消费者使用， 不因"仓库内零调用"判定为死代码而删除（2026-11-21 复查更正） |

### `TemplateNotFoundException` (class : Exception)

模板未找到异常

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string TemplateName` | property | 模板名称 |
| `public IReadOnlyList<string> SearchPaths` | property | 搜索路径列表 |
| `public TemplateNotFoundException(string templateName, IReadOnlyList<string> searchPaths) : base($"模板 '{templateName}' 未找到。已搜索路径: {string.Join(", ", searchPaths)}")` | ctor | 创建模板未找到异常 |

### `TemplateParseException` (class : Exception)

模板解析异常

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string TemplateName` | property | 模板名称 |
| `public IReadOnlyList<string> Errors` | property | 解析错误列表 |
| `public TemplateParseException(string templateName, IReadOnlyList<string> errors) : base($"模板 '{templateName}' 解析失败: {string.Join("; ", errors)}")` | ctor | 创建模板解析异常 |

### `TemplateRenderException` (class : Exception)

模板渲染异常

| 成员 | 种类 | 说明 |
|---|---|---|
| `public string TemplateName` | property | 模板名称 |
| `public int Line` | property | 错误行号 |
| `public int Column` | property | 错误列号 |
| `public TemplateRenderException(string templateName, string message, int line = 0, int column = 0, Exception? innerException = null) : base($"模板 '{templateName}' 渲染失败 (行 {line}, 列 {column}): {message}", innerException)` | ctor | 创建模板渲染异常 |

### `TemplateResource` (class)

模板可访问的资源对象（Hugo Resource 子集）： Name/Title/ResourceType/MediaType/Content/RelPermalink/Permalink/ Width/Height/Data（含 Integrity）。

| 成员 | 种类 | 说明 |
|---|---|---|
| `public required string Name` | property | 资源名（含相对路径，如 ananke/css/theme.css） |
| `public string? Title` | property | 资源标题（缺省回退 Name） |
| `public string ResourceType` | property | 资源类型（image/css/js/text/html/other） |
| `public string MediaType` | property | 媒体类型（text/css 等） |
| `public string Content` | property | 资源内容 |
| `public ReadOnlyMemory<byte>? BinaryContent` | property | 二进制载荷（位图图像专用）。非空时站点写出端优先用它， 不经 Content 的 UTF-8 往返（会破坏 PNG/JPEG 字节）； 位图在装载期不读文本（TemplateResourceFunctions.FileSystemResourceProvider）， Fill/Resize 等图像操作的产物靠此通道把**原图字节**带到输出 （尺寸变换为直通——与模板级 toCSS 同策略） |
| `public string RelPermalink` | property | 输出相对路径（发布后的 URL 路径，以 / 开头） |
| `public string Permalink` | property | 输出绝对路径 |
| `public string? SourcePath` | property | 磁盘源文件路径（文件系统资源装载时设置；Sass 等需要**按文件** 编译的场景用它解析相对 @import——不存在或非文件资源时为 null） |
| `public int Width` | property | 图像宽度（非图像为 0） |
| `public int Height` | property | 图像高度（非图像为 0） |
| `public bool IsImage` | property | 是否为图像资源 |
| `public string? Fingerprint` | property | 指纹（Fingerprint 后非空） |
| `public bool Published` | property | 是否已发布（Publish 后置位） |
| `public IReadOnlyDictionary<string, object> Params` | property | 资源级参数（Hugo .Params） |
| `public static TemplateResource Create(string name, string content, string baseUrl)` | method | 按类型构建资源（推断资源类型与媒体类型） |
| `public TemplateResource With(string? content = null, string? relPermalink = null, string? fingerprint = null)` | method | 同名同内容的新实例（用于变换链） |
| `public TemplateResource WithSourcePath(string path)` | method | 附带磁盘源路径的拷贝（文件系统资源装载用） |
| `public TemplateResource WithFingerprint(string algorithm = "sha256")` | method | 指纹化（Hugo resources.Fingerprint）：文件名插入内容哈希 （ theme.css → theme.abcdef12.css ），Integrity 为 sha256- base64 |

