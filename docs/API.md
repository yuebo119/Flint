# Flint API 参考

| 项目 | 内容 |
|---|---|
| 适用版本 | 0.4.2（2026-12-10） |
| 覆盖范围 | `Flint.Core` 全部 253 个 public 类型、1216 个 public 成员 |
| 逐成员签名 | [api-reference.md](./api-reference.md)，由脚本从源码生成 |
| 本文性质 | 手写指南：对象模型、装配步骤、扩展点、稳定性约定 |
| 不覆盖 | `Flint.Cli`（命令行行为见 [USAGE.md](./USAGE.md)）、`Flint.ThemeMigrator`（见 `theme-migrator/`）、`Flint.DevTools`（内部工具） |

Flint 尚未发布 NuGet 包，`Flint.Core` 以源码或项目引用的方式消费。本文的签名与本仓源码同步，引用外部二进制时以实际程序集为准。

---

## 1. 导读

### 1.1 三层 API

| 层 | 类型 | 谁在用 | 稳定性 |
|---|---|---|---|
| 入口层 | `SiteBuilder`、`DevServer`、`ModuleManager`、`ConfigLoader` | 想用 C# 驱动构建流程、嵌入 Flint 的应用 | 方法签名相对稳定 |
| 扩展层 | `ITemplateRenderer`、`IShortcodeProcessor`、`IContentParser`、`IAssetPipeline`、`IRenderHookRenderer` | 替换组件实现、注册自定义短代码 | 接口形状优先保持 |
| 支撑层 | 数据模型（`PageContext`、`ParsedContent`、`FrontMatter`）、缓存、模板函数实现 | 阅读与调试，一般不当入口调用 | 随实现演进，不承诺兼容 |

判断一个类型属于哪层：`Flint.Core.Abstractions` 命名空间下的接口是扩展层；`Site`、`Assets`、`Modules`、`Server` 下的具体类多数是入口层；`Templates` 下的函数类与 `Content.Shortcodes` 下的内置短代码属于支撑层。

### 1.2 对象模型：三段式与三个易混点

```
内容文件 ──ContentParser──▶ ParsedContent ──SiteBuilder 装配──▶ PageContext ──TemplateContext──▶ 渲染输出
ContentFile                 (单文件解析结果)                    (模板里的 page 对象)      (page + site)
```

| 类型 | 是什么 | 不是什么 |
|---|---|---|
| `ContentFile` | 文件级记录：路径、原始字节、修改时间 | 不是文章。没有标题、日期、正文 HTML |
| `ParsedContent` | 单文件解析产物：FrontMatter、HTML、字数、摘要、标题列表 | 不是模板对象。只在解析管线内部流转 |
| `PageContext` | 模板可见的页面：标题、URL、日期、分类、翻译、分页器 | 不是文件。同一个文件可以产出多个输出格式的页面实例 |

上一版文档把 `ContentFile` 描述成文章模型，这是最大的失真点。写扩展代码时如果拿 `ContentFile` 找标题，一定会落空。

### 1.3 稳定性约定

1. 版本未到 1.0，public 类型不承诺跨 minor 版本二进制兼容；升级前对照 `api-reference.md` 与本文件。
2. `Flint.Core.Abstractions` 的接口视为扩展点：新增成员会走 minor，删除或改签名会走 major 说明。
3. AOT 约束：所有模板可见的类型必须在 `FlintTemplateOptionsBuilder` 用 `[FluidRegister]` 登记，否则 AOT 下成员元数据被裁剪，模板取值返回空。自定义模型接入见 §9.5。

---

## 2. 五步装配：用 Core 构建站点

以下代码与 `src/Flint.Cli/Handlers/BuildHandler.cs` 的装配链路同构，去掉了 CLI 参数与日志。

```csharp
using Flint.Core.Assets;
using Flint.Core.Configuration;
using Flint.Core.Content;
using Flint.Core.Content.Shortcodes;
using Flint.Core.Models;
using Flint.Core.Site;
using Flint.Core.Templates;

var sourcePath = ".";

// 1. 配置：自动探测 Flint.toml / hugo.toml / config.yaml / config.json
var configLoader = new ConfigLoader();
var siteConfig = await configLoader.AutoLoadAsync(sourcePath);

// 2. 内容解析：Front Matter + Markdig + 短代码
var shortcodes = new ShortcodeProcessor(new ShortcodeRegistry());
var contentParser = new ContentParser(new FrontMatterParser(), new MarkdownParser(), shortcodes);
ContentParserDateSetup.Apply(contentParser, siteConfig, Path.Combine(sourcePath, siteConfig.ContentDir));

// 3. 模板：双引擎路由器，Fluid 兜底 .liquid，Scriban 兼容 Hugo 主题
var router = new TemplateEngineRouter(
    new FluidTemplateRenderer(Path.Combine(sourcePath, siteConfig.LayoutDir), siteConfig.BaseURL),
    () => new ScribanTemplateRenderer(Path.Combine(sourcePath, siteConfig.LayoutDir), siteConfig.BaseURL),
    TemplateEngineRouter.ParsePolicy(siteConfig));

// 4. 资源管道：图像、Sass、JS 压缩
var assets = new AssetPipeline();

// 5. 构建
var builder = new SiteBuilder(contentParser, router, assets, configLoader);
var result = await builder.BuildAsync(new BuildOptions
{
    SourcePath = sourcePath,
    OutputPath = "public"
});

Console.WriteLine($"{result.PagesBuilt} 页 / {result.AssetsProcessed} 资源 / {result.Duration.TotalMilliseconds:F0}ms");
foreach (var error in result.Errors)
{
    Console.Error.WriteLine($"{error.ErrorCode} {error.FilePath}:{error.Line} {error.Message}");
}
```

| 步骤 | 关键点 | 失败形态 |
|---|---|---|
| 配置 | 配置文件缺失时 `AutoLoadAsync` 抛 `FileNotFoundException`；内部依次做环境变量覆盖、校验、主题参数合并 | 配置语法错误按格式抛 `TomlException` 等；校验失败抛 `InvalidOperationException`，消息含逐项 `PropertyPath: Message` |
| 解析 | `ContentParserDateSetup.Apply` 把 `timeZone` 与 `enableGitInfo` 装配进解析器；无效时区名在此处 fail-fast | `FrontMatterParseException`、`ShortcodeNotFoundException`（`ThrowOnUnregistered` 为 true 时） |
| 模板 | 第三个参数决定引擎策略；纯 Fluid 站点不会构造 Scriban 渲染器 | 候选链全部未命中抛 `TemplateNotFoundException`，受 `BuildOptions.MissingLayout` 控制 |
| 资源 | `AssetPipeline` 无参构造使用默认处理器；如需自定义传入 `AssetPipelineOptions` | `SassCompilationException`、`JavaScriptBundleException` |
| 构建 | `BuildOptions.SourcePath` 与 `OutputPath` 是必需属性 | 构建失败体现在 `BuildResult.Success=false` 与 `Errors`，不抛异常 |

`SiteBuilderOptions` 可选，用于控制缓存与依赖登记：

| 属性 | 默认 | 用途 |
|---|---|---|
| `EnableCache` | false | 启用构建缓存 |
| `EnableContentCache` | false | 内容哈希缓存，建议只在 watch 模式开启 |
| `EnableDependencyTracking` | true | 渲染期依赖精确登记。一次性构建可设 false，跳过每页 `File.Exists` 过滤 |
| `CacheDirectory` | null | 缓存目录 |

---

## 3. 配置 API

### 3.1 ConfigLoader

```csharp
public sealed class ConfigLoader : IConfigLoader
{
    public ValueTask<SiteConfig> LoadAsync(string configPath, CancellationToken cancellationToken = default);
    public SiteConfig Load(string configPath);
    public ValueTask<SiteConfig> AutoLoadAsync(string directory, CancellationToken cancellationToken = default);
    public ValueTask SaveAsync(SiteConfig config, string configPath, ConfigFormat format = ConfigFormat.Toml, CancellationToken cancellationToken = default);
    public static SiteConfig? TryLoadConfigDirectory(string directory);
    public static string? FindConfigFile(string directory);
    public static bool HasConfigFile(string directory);
    public static SiteConfig GetDefaultConfig(string baseUrl = "http://localhost:1313/", string title = "My Site");
}
```

配置文件探测顺序由 `FindConfigFile` 决定，支持 TOML、YAML、JSON 三种格式（`ConfigFormat`）。`AutoLoadAsync` 的装配顺序固定为：加载（目录式 `config/_default/` 优先，其次单文件）→ 环境变量覆盖 → 校验 → 主题参数合并。`SaveAsync` 只用于生成或回写配置，构建管线不调用。

缺少配置文件时 `AutoLoadAsync` 抛 `FileNotFoundException`，不会静默使用默认值。`GetDefaultConfig` 只服务 `new site` 这类生成场景。

### 3.2 SiteConfig 字段分组

`SiteConfig` 有 40 余个属性，按用途分七组。逐字段签名见参考文档。

| 组 | 字段 | 说明 |
|---|---|---|
| 站点标识 | `BaseURL`、`Title`、`LanguageCode`、`Theme`、`ThemeNames`、`Engine`、`Copyright`、`Author` | `Theme` 支持逗号分隔的多主题，前面的优先；`ThemeNames` 是拆分后的只读列表；`Engine` 取 `auto`/`fluid`/`scriban` |
| 构建开关 | `BuildDrafts`、`BuildFuture`、`BuildExpired`、`BuildCache`、`DisableShortcodes`、`EnableInlineShortcodes`、`EnableGitInfo`、`OptimizeStaticImages` | `BuildCache` 与 `OptimizeStaticImages` 是 Flint 扩展，默认值分别为 true 与 false |
| 目录 | `ContentDir`、`LayoutDir`、`StaticDir`、`AssetDir`、`DataDir`、`PublishDir`、`ArchetypeDir` | 相对站点根目录 |
| 呈现 | `Paginate`、`PaginatePath`、`Permalinks`、`SummaryLength`、`DisablePathToLower`、`TimeZone` | `TimeZone` 为 IANA 名称，空串沿用本机时区 |
| 分类与菜单 | `Taxonomies`、`Menus` | 见 `TaxonomyConfig`、`MenuConfig` |
| 输出 | `Outputs`、`Params`、`Languages` | `Languages` 非空即多语言站点 |
| 子系统 | `Markup`、`Module`、`Security`、`Caches` | `Markup` 下挂 `GoldmarkConfig`、`HighlightConfig`、`TableOfContentsConfig` |

### 3.3 子配置模型

| 类型 | 用途 |
|---|---|
| `MarkupConfig` | Markdown 渲染总开关：`GoldmarkConfig`、`HighlightConfig`、`TableOfContentsConfig` |
| `PermalinkConfig` | 各 kind 的 URL 模式 |
| `TaxonomyConfig` | 分类法声明（`categories`、`tags` 等） |
| `MenuConfig` / `MenuItemConfig` | 站点级菜单 |
| `OutputConfig` | 输出格式（`OutputFormat`、`OutputFormats`） |
| `LanguageConfig` | 单语言配置（权重、语言名、参数） |
| `ModuleConfig` / `ModuleImport` / `ModuleMount` | 模块导入与挂载 |
| `SecurityConfig` | 安全策略（见 §8.3） |
| `CacheConfig` | 缓存开关与目录 |
| `AuthorConfig` | 站点作者 |
| `CascadeConfig` | front matter 级联 |

### 3.4 校验与环境覆盖

| 类型 | 用法 |
|---|---|
| `ConfigValidator` | `IConfigValidator` 实现：`Validate(SiteConfig)` 返回 `ValidationResult`（`IsValid` 与 `ValidationError` 列表）。`ConfigLoader` 内部自动调用，校验失败抛 `InvalidOperationException`；也可独立调用做预检 |
| `ConfigNormalizer` | 把 YAML/JSON 的宽松结构归一成强类型 `SiteConfig` |
| `EnvironmentOverrides` | 环境变量覆盖配置，前缀 `Flint_`，嵌套属性用 `__` 分隔（如 `Flint_MARKUP__GOLDMARK__UNSAFE=true`）。`ConfigLoader` 内部自动应用 |

### 3.5 TOML 兼容层

`ConfigParser` 解析 TOML，产出 `TomlTable`、`TomlTableArray`、`TomlArray` 三个容器类型，再由 `ConfigNormalizer` 转成 `SiteConfig`。解析失败抛 `TomlException`。

边界：`ConfigLoader.TryGetThemeName` 只解析 TOML 形态配置，YAML 或 JSON 配置的站点返回 null。

---

## 4. 内容解析 API

### 4.1 ContentParser

```csharp
public sealed class ContentParser : IContentParser
{
    public ContentParser();  // 使用默认 FrontMatterParser、MarkdownParser、ShortcodeProcessor
    public ContentParser(IFrontMatterParser frontMatterParser, IMarkdownParser markdownParser, ShortcodeProcessor shortcodeProcessor);

    public ShortcodeProcessor ShortcodeProcessor { get; }
    public TimeZoneInfo? SiteTimeZone { get; set; }
    public IGitDateProvider? GitDates { get; set; }

    public ValueTask<ParsedContent> ParseAsync(ContentFile file, CancellationToken cancellationToken = default);
    public ParsedContent Parse(ContentFile file);  // 仅同步测试上下文使用
    public IAsyncEnumerable<ParsedContent> ParseBatchAsync(IEnumerable<ContentFile> files, CancellationToken cancellationToken = default);
}
```

`Parse` 是明确标注的可测试性 seam，生产管线一律走 `ParseAsync`。解析全程是 CPU 操作，`ValueTask` 让同步完成路径零分配。

### 4.2 Front Matter

`FrontMatterParser` 支持 YAML、TOML、JSON，自动探测格式：

| 成员 | 用途 |
|---|---|
| `Parse(string content, TimeZoneInfo? siteTimeZone = null)` | 返回 `(FrontMatter, RemainingContent)` |
| `TryParse(...)` | 非异常路径，解析失败返回 false |
| `Serialize(FrontMatter, FrontMatterFormat)` | 回写元数据 |
| `DetectFormat(ReadOnlySpan<char>)` | 探测 `---`、`+++`、`{}` 三种分隔符 |

`FrontMatter` 的字段分四组：

| 组 | 字段 |
|---|---|
| 标识 | `Title`、`Slug`、`Type`、`Layout`、`Weight`、`Description`、`Summary` |
| 日期 | `Date`、`LastMod`、`PublishDate`、`ExpiryDate`、`DateSource`、`LastModSource` |
| 分类 | `Tags`、`Categories`、`Keywords` |
| 组织 | `Draft`、`Aliases`、`Author`、`Authors`、`Menus`、`Outputs`、`Cascade`、`Params`、`Format` |

`DateSource` 与 `LastModSource` 记录 Hugo 特殊日期源（`:git`、`:filemodtime`、`:filename`），由 `FrontMatterExtensions` 在装配期解析。

### 4.3 MarkdownParser

```csharp
public sealed class MarkdownParser : IMarkdownParser
{
    public MarkdownParser();                                  // 自动选择管道
    public MarkdownParser(bool useLightweight);               // 轻量管道
    public MarkdownParser(MarkdownPipeline pipeline);         // 自定义 Markdig 管道
    public MarkdownParser(RenderHooks renderHooks);           // 带渲染钩子

    public string ToHtml(string markdown);
    public string ToHtml(ReadOnlySpan<char> markdown);
    public IReadOnlyList<MarkdownHeading> ExtractHeadings(string markdown);
    public string ToPlainText(string markdown);
    public MarkdownAnalysis Analyze(string markdown);
    public int CountWords(string markdown);
    public TimeSpan CalculateReadingTime(string markdown, int wordsPerMinute = 200);
    public IReadOnlyList<MarkdownLink> ExtractLinks(string markdown);
    public IReadOnlyList<MarkdownImage> ExtractImages(string markdown);
}
```

`RenderHooks` 非 null 时，链接、图片、标题、代码块交给 `layouts/_markup/` 下的模板渲染，详见 §5.7。

### 4.4 短代码

| 类型 | 角色 |
|---|---|
| `IShortcodeProcessor` | 扩展接口：`Name`、`Description`、`ProcessAsync(ShortcodeContext, CancellationToken)` |
| `ShortcodeProcessorBase` | 基类，内置短代码全部继承它 |
| `ShortcodeProcessor` | 解析与调度器，持有 `IShortcodeRegistry` |
| `ShortcodeRegistry` | 注册表，`ShortcodeRegistry(registerBuiltins: true)` 构造时装入内置短代码 |
| `ShortcodeContext` | 执行上下文：`Parameters`、`PositionalArgs`、`InnerContent`、`Parent`、`Ordinal`、`IsSelfClosing` |

内置短代码（`Flint.Core.Content.Shortcodes`）：`figure`、`highlight`、`gist`、`instagram`、`param`、`qr`、`ref`、`relref`、`details`、`inline`、`liquid`（模板短代码）。

`ShortcodeProcessor.ThrowOnUnregistered` 默认 true：内容里出现未注册短代码即抛 `ShortcodeNotFoundException`。站点与主题的 `shortcodes/` 目录由 `SiteBuilder` 在构建时自动注册，站点目录优先，同目录内 `.liquid` 覆盖 `.html`。

### 4.5 日期与时区

| 类型 | 用途 |
|---|---|
| `ContentParserDateSetup.Apply(parser, config, contentDirectory)` | 把 `timeZone` 与 `enableGitInfo` 装配进解析器，无效时区名 fail-fast |
| `IGitDateProvider` / `GitDateProvider` | `:git` 日期源，读取文件最后提交时间 |
| `GoDateFormat` | Hugo 的 Go 日期格式符（`2006-01-02`）转 .NET 格式 |

### 4.6 内容缓存

| 类型 | 用途 |
|---|---|
| `ContentHashCache` | 内容哈希到解析结果的映射 |
| `ContentCacheStore` | 持久化缓存存储（`--cache` 的落盘层） |
| `ContentHasher` | 哈希计算 |

缓存键由路径、内容哈希、解析选项组成；模板或配置变化不在内容缓存失效范围内。

---

## 5. 模板 API

### 5.1 双引擎路由

Flint 自 2026-10-19 起为双引擎：Fluid（Liquid 语法）主力，Scriban 负责 Hugo 主题兼容。路由由 `TemplateEngineRouter` 按 `SiteConfig.Engine` 决定：

| engine 值 | 策略 | 行为 |
|---|---|---|
| `auto`（默认） | `TemplateEnginePolicy.Auto` | `.liquid` 模板与 Fluid 原生站点内置回退走 Fluid；Hugo 主题 `.html`、ThemeMigrator 产物、Scriban 内置模板走 Scriban |
| `fluid` | `TemplateEnginePolicy.Fluid` | 全站 Fluid（实验模式） |
| `scriban` | `TemplateEnginePolicy.Scriban` | 全站 Scriban（兼容模式） |

```csharp
public sealed partial class TemplateEngineRouter : ITemplateRenderer, IShortcodeRenderer, IRenderHookRenderer
{
    public TemplateEngineRouter(FluidTemplateRenderer fluidRenderer, ScribanTemplateRenderer scribanRenderer, TemplateEnginePolicy policy);
    public TemplateEngineRouter(FluidTemplateRenderer fluidRenderer, Func<ScribanTemplateRenderer> scribanRendererFactory, TemplateEnginePolicy policy);

    public static TemplateEnginePolicy ParsePolicy(string? engine);
    public static TemplateEnginePolicy ParsePolicy(SiteConfig config);

    public TemplateEnginePolicy Policy { get; }
    public FluidTemplateRenderer FluidRenderer { get; }
    public ScribanTemplateRenderer ScribanRenderer { get; }  // 懒构造
}
```

工厂构造的存在意义：纯 Fluid 站点构建全程不构造 Scriban 渲染器，Scriban 程序集不被加载。读取 `ScribanRenderer` 属性会触发构造，判断依赖时用 `IsScribanConstructed`。

### 5.2 ITemplateRenderer 契约

`SiteBuilder` 只依赖接口，自定义渲染器实现以下成员即可替换引擎：

| 成员 | 语义 |
|---|---|
| `RenderAsync(templateName, context)` | 按模板名渲染 |
| `RenderPageAsync(PageTemplateQuery, context)` | 页面感知渲染：候选链解析后渲染，未命中抛 `TemplateNotFoundException` |
| `PageTemplateExists(query)` | 物理模板存在性，不含内置兜底 |
| `TemplateExists(name)` / `TemplateFileIsEmpty(name)` | 存在性与空文件判定（空 404 模板视为缺失，对齐 Hugo） |
| `RenderTemplateFileAsync(filePath, context)` | 指定文件渲染，用于 `robots.txt` 等非 HTML 模板 |
| `GetDependencies(name)` | 模板依赖闭包，增量构建使用 |
| `PrecompileTemplatesAsync()` | 预编译 |

`GetDependencies` 是正则近似的静态依赖收集，精确依赖由 `RenderDependencyTracker` 在渲染期记录。

### 5.3 渲染器构造

```csharp
// Fluid
public FluidTemplateRenderer(
    string templatesPath,
    string baseUrl = "",
    IBuiltinTemplateProvider? builtins = null,
    ITemplateResourceProvider? resources = null,
    params string[] themeTemplatePaths);

// Scriban
public ScribanTemplateRenderer(
    string templatesPath,
    string baseUrl,
    TemplateEnvironmentInfo environment,
    ITemplateResourceProvider? resources,
    params string[] themeTemplatePaths);
```

| 参数 | 说明 |
|---|---|
| `templatesPath` | `layouts/` 目录绝对或相对路径 |
| `baseUrl` | 站点根 URL，`abs_url` 等函数使用 |
| `builtins` | 内置回退模板提供者，null 时用默认 |
| `resources` | `resources.*` 命名空间的数据源，null 时注册为空对象（模板访问得 null 不崩溃） |
| `themeTemplatePaths` | 主题模板目录，按优先级排列，站点模板优先 |

两个渲染器的测试专用构造接受 `TimeProvider`，用于确定性时间。`InvalidateMtimeCache` 用于清空模板 mtime 短窗缓存，构建入口每次调用。

### 5.4 模板查找链

`PageTemplateQuery` 是查找链的输入，字段全部来自页面自身特征：

| 字段 | 说明 |
|---|---|
| `Kind` | `home` / `page` / `section` / `taxonomy` / `term` |
| `Layout` | front matter 的 `layout`，优先提示非强制 |
| `DeclaredType` | front matter 显式 `type`，未声明为 null |
| `EffectiveType` | 生效 type：显式声明优先，其次根 section 名 |
| `Section` | 一级路径段 |
| `Taxonomy` | taxonomy 名（`categories` 等） |
| `OutputFormat` | `html` / `rss` / `json`，非 html 时候选名带 `.{format}` 后缀 |

候选链规则与 Hugo lookup order 对齐，完整顺序见 `docs/LIQUID-GUIDE.md` §2.3 与 `docs/CONVENTIONS.md` §8。查找链全部未命中时：`BuildOptions.MissingLayout` 为 `Error`（默认）抛 `TemplateNotFoundException`，为 `Skip` 跳过该页面继续构建。

### 5.5 模板上下文对象

| 类型 | 对应模板变量 | 关键内容 |
|---|---|---|
| `TemplateContext` | 根上下文 | `Page`、`Site`、`Params`、`Data`、`Language`、`IsHome`、`IsList`、`IsSingle` |
| `PageContext` | `page` | 标题、URL、日期、分类、摘要、`PrevPage`/`NextPage`、`Translations`、`Paginator`、`Pages`、`Terms`、`MenuEntries` |
| `SiteContext` | `site` | `Pages`、`RegularPages`、`Taxonomies`、`Menus`、`Config`、`Data`、`Translations`、`TranslationsByLanguage` |
| `MenuCollection` / `MenuItem` | `site.menus` | 菜单与条目，条目含 `Page` 语义与激活判定 |
| `TaxonomyCollection` / `TaxonomyTerm` | `site.taxonomies` | 分类与词条 |
| `PaginatorView` / `PaginatorPageGroup` | `page.paginator` | 分页视图，含页码、总页数、相邻页 |
| `TranslationLink` | `page.translations` | 同源翻译副本（语言、URL） |
| `MarkdownHeading` | `page.headings` / 目录 | 标题层级、锚点 |

字段语义与 Hugo 的对照见 `docs/HUGO-COMPAT-MATRIX.md`；Fluid 3 的成员访问走 `FlintMemberAccessStrategy`（snake_case 归一）加 `[FluidRegister]` 预生成访问器。

### 5.6 模板函数

| 类型 | 位置 | 说明 |
|---|---|---|
| `BuiltinTemplateFunctions` | Scriban 侧 | `RegisterFunctions(ScriptObject)` 注册字符串、日期、集合、URL、数学、数组函数，内部使用 |
| `FluidResourceFilters`（internal） | Fluid 侧 | `resources.*`、`css.*`、`image.*` 等过滤器注册在 FilterCollection。源码内扩展点，不对库消费者公开 |
| `StoreFunction` / `StoreOp` | Scriban 侧 | `store.*` 命名空间（Hugo `Scratch` 等价） |
| `PagesByDateFunction` 等 | Scriban 侧 | `where`、`sort`、`group_by`、`related` 等页面集合函数的实现 |
| `FlintTemplateOptionsBuilder` | Fluid 侧 | `[FluidRegister]` 清单：模板可见模型的访问器预生成，AOT 必需 |

模板里可用的完整函数清单（Fluid 72 个内置 + Flint 追加，Scriban 侧对照）见 `docs/LIQUID-GUIDE.md` §3。本文不复述函数表，避免双写漂移。

自定义函数：当前没有公开的注册入口（§9.4 说明现状与替代路径）。

### 5.7 渲染钩子

`RenderHooks` 把 Markdown 的链接、图片、标题、代码块渲染交给模板：

```csharp
public static RenderHooks? Load(string layoutsDirectory, ScribanTemplateRenderer renderer,
    IEnumerable<string>? themeLayoutDirectories = null, FluidTemplateRenderer? fluid = null);

public static RenderHooks? LoadFluid(string layoutsDirectory, FluidTemplateRenderer renderer,
    IEnumerable<string>? themeLayoutDirectories = null);
```

对应模板文件：`layouts/_markup/render-link.html`（或 `.liquid`）、`render-image`、`render-heading`、`render-codeblock`、`render-codeblock-<lang>`。目录或模板不存在时返回 null，走 Markdig 默认渲染，零开销。

---

## 6. 站点构建 API

### 6.1 SiteBuilder

```csharp
public sealed partial class SiteBuilder : ISiteBuilder
{
    public SiteBuilder(
        IContentParser contentParser,
        ITemplateRenderer templateRenderer,
        IAssetPipeline assetPipeline,
        IConfigLoader configLoader,
        SiteBuilderOptions? options = null);

    public ValueTask<BuildResult> BuildAsync(BuildOptions options, CancellationToken cancellationToken = default);
    public ValueTask<BuildResult> IncrementalBuildAsync(BuildOptions options, IReadOnlyList<string> changedFiles, CancellationToken cancellationToken = default);
    public ValueTask CleanAsync(string outputPath, CancellationToken cancellationToken = default);
}
```

构建管线：加载配置（`BuildOptions.PreloadedConfig` 存在时跳过重复加载）→ 扫描内容 → 解析 → 组装 `PageContext` → 渲染 → 处理资源 → 写盘 → 生成分类页、分页页、Feed、Sitemap。

### 6.2 BuildOptions 与 BuildResult

`BuildOptions`（构建输入）：

| 属性 | 默认 | 说明 |
|---|---|---|
| `SourcePath` | 必需 | 站点根目录 |
| `OutputPath` | 必需 | 输出目录 |
| `MissingLayout` | `Error` | 缺模板时的行为：`Error` 失败 / `Skip` 跳过 |
| `CleanOutput` | false | 构建前清空输出目录（`--clean`），对齐 Hugo 语义 |
| `Minify` | false | 压缩输出 |
| `IncludeDrafts` / `IncludeFuture` / `IncludeExpired` | false | 内容过滤 |
| `Parallelism` | CPU 核心数 | 并行度 |
| `EnableCache` / `CachePath` | false / null | 缓存开关与目录 |
| `PreferredUrls` | null | fast render mode：模板变化时只重渲染这些 URL |
| `OptimizeStaticImages` | false | static 下图片走处理管线 |
| `BaseUrl` | null | 覆盖配置文件 |
| `PreloadedConfig` | null | 已加载的 `SiteConfig`，避免重复加载 |
| `Environment` / `Verbose` / `Debug` | null / false / false | 环境名与日志 |

`BuildResult`（构建输出）：

| 属性 | 说明 |
|---|---|
| `Success` | 是否成功 |
| `PagesBuilt` / `AssetsProcessed` | 页面数与资源数 |
| `Duration` / `MemoryUsed` | 实际耗时与内存峰值 |
| `Errors` / `Warnings` | `BuildError` / `BuildWarning` 列表 |
| `OutputPath` | 输出目录 |

`BuildError` 含 `ErrorCode`、`Message`、`FilePath`、`Line`、`Column`、`Context`、`Suggestion`、`Severity`。构建失败不抛异常，检查 `Success` 与 `Errors`。

### 6.3 增量构建

| 类型 | 用途 |
|---|---|
| `IncrementalBuilder` | `RegisterDependency(file, dependsOn)` 与 `GetAffectedFiles(changedFiles)`，文件级依赖图 |
| `RenderDependencyTracker` | 渲染期精确依赖记录（T4.3）：模板、partial、数据文件的实际读取 |
| `FileChangeEvent` / `FileChangeType` / `IFileWatcher` / `FileWatcher` | 监听模式的文件变化事件 |

`IncrementalBuildAsync` 的 `changedFiles` 是相对站点根的路径列表。模板依赖变化会重渲染受影响页面；`PreferredUrls` 进一步把重渲染限制到最近访问的 URL。

### 6.4 分页

| 类型 | 用途 |
|---|---|
| `PaginationService` | 分页计算，产出 `Paginator` |
| `Paginator` | 分页数据：页码、总页数、当前页条目、相邻页 |
| `PaginatorView` / `PaginatorPageGroup` / `PaginatorGroupBoundary` | 模板可见的分页视图（`page.paginator`） |

### 6.5 分类法

| 类型 | 用途 |
|---|---|
| `TaxonomyService` | 词条聚合与排序（`TaxonomySortBy`） |
| `TaxonomyPageGenerator` | 生成 taxonomy 与 term 页面 |
| `TaxonomyPageInfo` / `TaxonomyPageType` | 页面生成元数据与页面种类 |
| `TaxonomyCollection` / `TaxonomyTerm` | 模板可见的集合 |

### 6.6 Feed、Sitemap 与输出格式

| 类型 | 用途 |
|---|---|
| `FeedGenerator` / `FeedOptions` | RSS、Atom、JSON Feed 生成 |
| `SitemapGenerator` / `SitemapOptions` | sitemap.xml，支持分片 |
| `OutputFormat` / `OutputFormats` | 输出格式定义与注册表 |
| `MenuBuilder` | 菜单聚合（配置菜单 + front matter 菜单） |
| `DataFileLoader` | `data/` 下的 YAML/JSON/TOML 加载 |

### 6.7 页面树

`Flint.Core.Site.PageTrees` 提供页面集合的索引结构：

| 类型 | 用途 |
|---|---|
| `PageTree` | 页面树根，按路径索引 |
| `PageTreeNode` | 节点，含直接子页与指标 |
| `PageTreeWalker` | 遍历器 |
| `RadixTree` | 前缀树，路径查找 |
| `PageBundleType` | `leaf` / `branch` / `single`，对齐 Hugo bundle 语义 |

---

## 7. 资源管道 API

### 7.1 AssetPipeline

```csharp
public sealed class AssetPipeline : IAssetPipeline
{
    public AssetPipeline(
        AssetPipelineOptions? options = null,
        IImageProcessor? imageProcessor = null,
        ISassCompiler? sassCompiler = null,
        IJavaScriptBundler? jsBundler = null);

    public ValueTask<ProcessedAsset> ProcessAsync(AssetFile asset, CancellationToken cancellationToken = default);
    public ValueTask<IReadOnlyList<ProcessedAsset>> ProcessBatchAsync(IReadOnlyList<AssetFile> assets, CancellationToken cancellationToken = default);
    public IAsyncEnumerable<ProcessedAsset> ProcessStreamAsync(IAsyncEnumerable<AssetFile> assets, CancellationToken cancellationToken = default);
    public void ClearMemoryCache();
    public int MemoryCacheCount { get; }
}
```

`AssetFile` 是输入记录：`SourcePath`、`MediaType`、`Content`、`ModifiedTime`。`ProcessedAsset` 是输出记录：`OutputPath`、`MediaType`、`Content`、`ContentHash`（SHA256）。`AssetPipelineOptions` 控制 CSS 压缩、JS 默认打包选项、源目录与输出目录。

### 7.2 处理器

| 类型 | 用途 |
|---|---|
| `ImageProcessor` / `IImageProcessor` | 图像解码、缩放、格式转换（`ImageProcessingOptions`、`ResizeMode`、`ImageFormat`） |
| `SassCompiler` / `ISassCompiler` | Sass/SCSS 编译（`SassOptions`、`SassOutputStyle`） |
| `JavaScriptBundler` / `IJavaScriptBundler` | JS 打包与压缩（`BundleOptions`、`JsOutputFormat`） |
| `CssMinifier` | CSS 压缩 |
| `FileSystemResourceProvider` | `resources.*` 的文件系统数据源 |

### 7.3 缓存

| 类型 | 用途 |
|---|---|
| `DiskAssetCache` | 内容寻址的磁盘缓存（`IContentAddressableCache`） |
| `AssetIndexStore` / `AssetIndexEntry` | 资源索引，增量构建判定复用 |
| `CacheStatistics` | 命中率与容量统计 |

---

## 8. 模块、服务器与安全

### 8.1 ModuleManager

```csharp
public sealed partial class ModuleManager : IDisposable
{
    public ModuleManager(string sitePath);

    public ValueTask<ModuleDescriptor> GetAsync(string repository, string? version = null, CancellationToken cancellationToken = default);
    public ValueTask UpdateAsync(string moduleName, string? version = null, CancellationToken cancellationToken = default);
    public ValueTask<IReadOnlyList<ModuleDescriptor>> ListAsync(CancellationToken cancellationToken = default);
    public ValueTask InitAsync(string path, CancellationToken cancellationToken = default);
    public ValueTask RemoveAsync(string moduleName, CancellationToken cancellationToken = default);
}
```

模块安装在 `themes/` 下，版本锁定于 `Flint.lock`（含 SHA256），下载有超时与大小上限。`ModuleDescriptor` 含名称、版本、仓库、本地路径与主题元数据（`Description`、`License`、`MinVersion`、`Tags`）。

### 8.2 DevServer

```csharp
public sealed class DevServer : IDevServer, IDisposable
{
    public DevServer(ISiteBuilder siteBuilder);
    public bool IsRunning { get; }
    public string? ServerUrl { get; }
    public Task StartAsync(DevServerOptions options, CancellationToken cancellationToken = default);
    public Task StopAsync(CancellationToken cancellationToken = default);
}
```

`DevServerOptions`：`SourcePath`、`OutputPath`（必需）、`Port`（默认 1313）、`LiveReload`、`OpenBrowser`、`UseHttps`、`BindAddress`、`IncludeDrafts`、`IncludeFuture`、`Verbose`。

配套类型：`FileWatcher`、`LiveReloadNotifier`、`LiveReloadScript`、`LiveReloadMessage`、`RecentUrlQueue`（fast render mode 的访问记录）。

### 8.3 安全

| 类型 | 用途 |
|---|---|
| `SecurityConfig` | 安全配置：`AllowedDomains`（HTTP 域名白名单）、`AllowedCommands`（可执行命令白名单）、`HttpTimeout`（秒）、`AutoEscapeTemplates`（严格转义开关，默认 false） |
| `CommandInputValidator` | 外部命令输入白名单校验：`IsValidRemoteUrl`（拒绝以 `-` 开头、含空白或控制字符、协议不在白名单的输入）、`IsValidS3Bucket`（S3 桶名规则） |
| `HtmlAttributeEncoder` | 模板输出的属性转义 |

---

## 9. 扩展开发

### 9.1 自定义短代码（可用）

```csharp
using Flint.Core.Content.Shortcodes;

public sealed class NoticeShortcode : ShortcodeProcessorBase
{
    public override string Name => "notice";
    public override string Description => "提示框短代码";

    public override ValueTask<string> ProcessAsync(ShortcodeContext context, CancellationToken cancellationToken = default)
    {
        var text = context.Parameters.TryGetValue("text", out var value) ? value : "";
        return ValueTask.FromResult($"<div class=\"notice\">{text}</div>");
    }
}

var registry = new ShortcodeRegistry();
registry.Register(new NoticeShortcode());

var parser = new ContentParser(new FrontMatterParser(), new MarkdownParser(), new ShortcodeProcessor(registry));
```

内容中的调用形态：`{{< notice text="注意" >}}`。参数值类型是 `string`，不是 `object`。站点级短代码目录由 `SiteBuilder` 自动注册，CLI 用户不需要手写这段装配。

### 9.2 自定义渲染钩子（可用）

在站点 `layouts/_markup/` 下放置 `render-link.html`、`render-image.liquid` 等模板即可生效，不需要写 C#。装配由 `RenderHooks.Load` 完成，`MarkdownParser(RenderHooks)` 接收。模板变量为最小键值集（`destination`、`text`、`plain_text`、`level`、`id`），无页面与站点对象。

### 9.3 替换内容解析器（可用）

实现 `IContentParser` 的三个方法并传入 `SiteBuilder`。`ParseAsync` 是主路径，`Parse` 只服务同步测试。自定义实现必须设置 `ShortcodeProcessor` 属性，`SiteBuilder` 通过它注册站点短代码。

### 9.4 自定义模板函数（当前无公开入口）

现状：Flint 没有提供类似 `renderer.RegisterFunction(...)` 的公开 API。上一版文档中的该示例不存在，已删除。

可行路径：

| 路径 | 做法 | 适用 |
|---|---|---|
| 源码扩展 | 在 `BuiltinTemplateFunctions`（Scriban 侧）或 `FluidResourceFilters`（internal，Fluid 侧，`FilterCollection.AddFilter`）注册，随源码构建 | 内部开发与 fork |
| 短代码替代 | 用模板短代码（`LiquidTemplateShortcode`）在内容里表达逻辑 | 不引入新函数 |
| 主题 partial | 把逻辑写成 `layouts/partials/` 模板，用 `include` 复用 | 纯模板场景 |

新增模板可见的模型类型必须同步登记 `FlintTemplateOptionsBuilder`（§9.5），否则 AOT 下取值为空。

### 9.5 AOT 登记：新增模板可见模型

模板要访问的类型必须在 `FlintTemplateOptionsBuilder` 上加 `[FluidRegister(typeof(T))]`，并同步 `RegisteredTypes` 集合（两者均为源码内维护）。两处必须一致，测试会校验。漏登记的后果：Debug 下正常，AOT 下成员元数据被裁剪，模板取值返回 null 或空串。

---

## 10. 维护与重新生成

`api-reference.md` 与本文附录的类型索引由脚本从源码提取：

```bash
dotnet run --file scripts/api-extract.cs -- src/Flint.Core --out docs/api-reference.md --index tmp/type-index.md
```

规则：

1. public 类型或成员变更后重跑脚本，把 `tmp/type-index.md` 替换本文附录 A 的表格。
2. 本文 §1 至 §9 为手写内容，脚本不覆盖。签名变更时同步手写部分的示例。
3. 脚本本身依赖 `Microsoft.CodeAnalysis.CSharp`，只在开发机运行，不参与构建与发布。

---

## 附录 A：完整类型索引

下表列出全部 253 个 public 类型。成员签名与一句话说明见 [api-reference.md](./api-reference.md)。


| 类型 | 种类 | 命名空间 | 成员 | 说明 |
|---|---|---|---|---|
| `FlintInfo` | class |  | 6 | Flint 版本和元数据信息 |
| `BundleOptions` | class | Abstractions | 6 | JavaScript 打包选项 |
| `CacheStatistics` | record struct | Abstractions | 5 | 缓存统计信息 |
| `FileChangeEvent` | record struct | Abstractions | 4 | 文件变化事件 |
| `FileChangeType` | enum | Abstractions | 4 | 文件变化类型 |
| `IAssetPipeline` | interface | Abstractions | 3 | 资源处理管道接口 |
| `IConfigLoader` | interface | Abstractions | 4 | 配置加载器接口 |
| `IConfigValidator` | interface | Abstractions | 1 | 配置验证器接口 |
| `IContentAddressableCache` | interface | Abstractions | 6 | 内容寻址缓存接口 |
| `IContentParser` | interface | Abstractions | 4 | 内容解析器接口 负责解析 Markdown 文件并生成 ParsedContent |
| `IDevServer` | interface | Abstractions | 4 | 开发服务器接口 |
| `IFileWatcher` | interface : IDisposable | Abstractions | 3 | 文件监视器接口 |
| `IFrontMatterParser` | interface | Abstractions | 4 | Front Matter 解析器接口 |
| `IGitDateProvider` | interface | Abstractions | 1 | 内容文件 git 最后提交时间提供方（Hugo :git 日期源）。 实现应在站点级缓存全量 git log 映射... |
| `IImageProcessor` | interface | Abstractions | 3 | 图像处理器接口 |
| `IJavaScriptBundler` | interface | Abstractions | 2 | JavaScript 打包器接口 |
| `ILiveReloadNotifier` | interface | Abstractions | 3 | 热重载通知器接口 |
| `IMarkdownParser` | interface | Abstractions | 10 | Markdown 解析器接口 负责将 Markdown 文本转换为 HTML |
| `ISassCompiler` | interface | Abstractions | 1 | Sass 编译器接口 |
| `IShortcodeProcessor` | interface | Abstractions | 3 | 短代码处理器接口 |
| `IShortcodeRegistry` | interface | Abstractions | 4 | 短代码注册表接口 |
| `ISiteBuilder` | interface | Abstractions | 3 | 站点构建器接口 |
| `ITemplateRenderer` | interface | Abstractions | 11 | 模板渲染器接口 |
| `ImageInfo` | record struct | Abstractions | 6 | 图像信息 |
| `JsOutputFormat` | enum | Abstractions | 3 | JavaScript 输出格式 |
| `MarkdownAnalysis` | record | Abstractions | 7 | Markdown 单次解析的完整分析结果 |
| `MarkdownHeading` | class | Abstractions | 4 | Markdown 标题信息 |
| `MarkdownImage` | class | Abstractions | 4 | Markdown 图片信息 |
| `MarkdownLink` | class | Abstractions | 4 | Markdown 链接信息 |
| `MenuCollection` | class | Abstractions | 1 | 菜单集合 |
| `MenuItem` | record | Abstractions | 11 | 菜单项 |
| `ModuleDescriptor` | class | Abstractions | 8 | 模块描述 |
| `PageContext` | class | Abstractions | 54 | 页面上下文 |
| `PaginatorGroupBoundary` | record struct | Abstractions | 1 | 分组分页的**边界**：组键 + 该组项目数（按扁平化顺序） |
| `PaginatorPageGroup` | record | Abstractions | 1 | 分组分页的**一组**：组键 + 该组在当前页里的页面 |
| `PaginatorView` | class | Abstractions | 26 | 分页视图（C1）：一个列表页被切成 N 个 pager 时，某一页的绑定数据。 对齐 Hugo Pager 字段子... |
| `SassOptions` | class | Abstractions | 4 | Sass 编译选项 |
| `SassOutputStyle` | enum | Abstractions | 2 | Sass 输出样式 |
| `ShortcodeContext` | record struct | Abstractions | 9 | 短代码上下文 |
| `ShortcodeParent` | record | Abstractions | 1 | 父短代码链上的一个节点（Hugo .Parent 的模板视角）。 |
| `SiteContext` | class | Abstractions | 19 | 站点上下文 |
| `TaxonomyCollection` | class | Abstractions | 1 | 分类系统集合 |
| `TaxonomyTerm` | class | Abstractions | 5 | 分类术语 |
| `TemplateContext` | class | Abstractions | 11 | 模板上下文 |
| `TranslationLink` | class | Abstractions | 3 | 翻译副本链接（对齐 Hugo .Page.Translations 的元素形态： 语言码、语言显示名、该语言副本的... |
| `ValidationError` | record struct | Abstractions | 5 | 验证错误 |
| `ValidationResult` | record struct | Abstractions | 4 | 验证结果 |
| `AssetIndexEntry` | record | Assets | 1 | 单条资产索引条目（路径均为相对路径，跨机器/checkout 可移植） |
| `AssetIndexStore` | class | Assets | 6 | 资产索引（单 blob，全量重写；条目 = 源相对路径 + 源 mtime/size + 产物信息） |
| `AssetPipeline` | class : IAssetPipeline | Assets | 6 | 资源处理管道实现 整合图像处理、Sass 编译、JavaScript 打包等资源处理器 支持并行处理和缓存 |
| `AssetPipelineOptions` | class | Assets | 13 | 资源管道配置选项 |
| `CssMinifier` | class | Assets | 1 | CSS 压缩器。Lightning CSS 不可用时回退简单压缩，避免强依赖外部 CLI。 |
| `DiskAssetCache` | class : IContentAddressableCache | Assets | 9 | 磁盘资源缓存 以"内容哈希 + 选项指纹"为键（键由 AssetPipeline 组成），产物落盘跨进程复用； 目... |
| `ImageProcessor` | class : IImageProcessor | Assets | 3 | 图像处理器实现 支持图像缩放、裁剪、旋转、格式转换和响应式图像生成 |
| `JavaScriptBundleException` | class : Exception | Assets | 2 | JavaScript 打包异常 |
| `JavaScriptBundler` | class : IJavaScriptBundler | Assets | 2 | JavaScript 打包器实现 使用 esbuild 进行 JavaScript 打包、转译和压缩 |
| `SassCompilationException` | class : Exception | Assets | 3 | Dart Sass 编译失败。携带源文件路径与 CLI stderr 明细。 |
| `SassCompiler` | class : ISassCompiler, IDisposable | Assets | 2 | Sass/SCSS 编译器实现 统一调用外部 Dart Sass CLI（FLINT_SASS / PATH / ... |
| `AuthorConfig` | class | Configuration | 3 | 作者配置 |
| `CacheConfig` | class | Configuration | 3 | 缓存配置 |
| `ConfigFormat` | enum | Configuration | 3 | 配置格式 |
| `ConfigLoader` | class : IConfigLoader | Configuration | 9 | 配置加载器实现 支持自动检测配置文件格式 |
| `ConfigNormalizer` | class | Configuration | 2 | 配置树归一化器 将 TOML/JSON 解析产物统一为 Dictionary&lt;string, object&... |
| `ConfigParser` | class | Configuration | 12 | 配置解析器 - 支持 TOML、YAML、JSON 三种格式 提供解析和序列化功能，确保往返一致性 |
| `ConfigValidator` | class : IConfigValidator | Configuration | 1 | 配置验证器 - 验证站点配置的有效性 |
| `EnvironmentOverrides` | class | Configuration | 3 | 环境变量覆盖处理器 支持通过环境变量覆盖配置文件中的值 |
| `GoldmarkConfig` | class | Configuration | 2 | Goldmark 配置 |
| `GoldmarkExtensions` | class | Configuration | 6 | Goldmark 扩展配置 |
| `HighlightConfig` | class | Configuration | 4 | 代码高亮配置 |
| `LanguageConfig` | class | Configuration | 5 | 语言配置 |
| `MarkupConfig` | class | Configuration | 3 | Markdown 渲染配置 |
| `MenuConfig` | class | Configuration | 1 | 菜单配置 |
| `MenuItemConfig` | record | Configuration | 8 | 菜单项配置 |
| `ModuleConfig` | class | Configuration | 1 | 模块配置 |
| `ModuleImport` | class | Configuration | 3 | 模块导入 |
| `ModuleMount` | class | Configuration | 2 | 模块挂载点 |
| `OutputConfig` | class | Configuration | 5 | 输出配置 |
| `PermalinkConfig` | class | Configuration | 4 | 永久链接配置 |
| `SecurityConfig` | class | Configuration | 4 | 安全配置 |
| `SiteConfig` | class | Configuration | 39 | 站点配置 |
| `TableOfContentsConfig` | class | Configuration | 3 | 目录配置 |
| `TaxonomyConfig` | class | Configuration | 2 | 分类配置 |
| `ThemeParamsMerger` | class | Configuration | 1 |  |
| `TomlArray` | class : List<object?> | Configuration | 0 | TOML 数组：普通数组。 |
| `TomlException` | class : Exception | Configuration | 2 | TOML 解析失败。替代原 TomlException，保留 catch 语义。 |
| `TomlTable` | class : Dictionary<string, object?> | Configuration | 0 | TOML 表：键值对，值可以是标量、TomlTable、TomlArray、TomlTableArray。 |
| `TomlTableArray` | class : List<TomlTable> | Configuration | 0 | TOML 表数组：[[key]] 形态。 |
| `Translations` | class | Configuration | 1 |  |
| `ContentCacheStore` | class | Content | 10 | 持久内容缓存（单 blob，追加式记录流；条目 = 相对路径 + mtime + 原始字节） |
| `ContentHashCache` | class | Content | 4 | 内容哈希缓存（内存版，随构建器生命周期） 用于跳过未变化的文件，加速增量构建 |
| `ContentHasher` | class | Content | 6 | 内容哈希计算器 |
| `ContentParser` | class : IContentParser | Content | 8 | 内容解析器实现 整合 Front Matter、Markdown、短代码解析，构建 ParsedContent |
| `ContentParserDateSetup` | class | Content | 1 | 站点装配辅助：把 Hugo 日期处理链配置（ timeZone / enableGitInfo ）应用到内容解析器... |
| `FrontMatterParseException` | class : FormatException | Content | 4 | Front Matter 解析异常 当文档存在完整的 Front Matter 分隔符但内容格式错误时抛出， 用于... |
| `FrontMatterParser` | class | Content | 4 | Front Matter 解析器——日期与时区语义部分 （主文件：FrontMatterParser.cs，含类声... |
| `GitDateProvider` | class : IGitDateProvider | Content | 2 | Hugo :git 日期源实现。 首次查询时对站点仓库执行一次 git log --format=%cI --na... |
| `HookedCodeBlockRenderer` | class : MarkdownObjectRenderer<HtmlRenderer, FencedCodeBlock> | Content | 1 | 代码块的钩子渲染器（对齐 Hugo render-codeblock）： 语言专属钩子（render-codebl... |
| `HookedHeadingRenderer` | class : MarkdownObjectRenderer<HtmlRenderer, HeadingBlock> | Content | 1 | 标题的钩子渲染器。id 取自动锚点扩展写入的 HtmlAttributes（可能为空） |
| `HookedLinkRenderer` | class : MarkdownObjectRenderer<HtmlRenderer, LinkInline> | Content | 1 | 链接与图片的钩子渲染器：图片优先走 render-image，其次 render-link （Hugo 中两者独立... |
| `MarkdownParser` | class : IMarkdownParser | Content | 14 | Markdown 解析器实现 使用 Markdig 库，支持 CommonMark、GFM 扩展、代码高亮和数学公式 |
| `RenderHooks` | class | Content | 8 | Markdown 渲染钩子集合：链接/图片/标题的定制渲染模板。 每个委托把钩子变量（destination/te... |
| `TocRenderer` | class | Content | 1 | 标题列表 → 目录 HTML（Hugo .TableOfContents / .Fragments.ToHTML 形状） |
| `DetailsShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | details 短代码（Hugo v0.140+ 内建）：可折叠内容块。 用法： {{&lt; details s... |
| `FigureShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | figure 短代码 - 图片展示 用法: {{&lt; figure src="image.jpg" title... |
| `GistShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | gist 短代码 - GitHub Gist 嵌入 用法: {{&lt; gist user gist_id [f... |
| `HighlightShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | highlight 短代码 - 代码高亮 用法: {{&lt; highlight go "linenos=tab... |
| `InlineShortcode` | class : IShortcodeProcessor | Content.Shortcodes | 5 | 内容内定义并即刻渲染的短代码（Hugo inline shortcodes）。 渲染体即短代码的 InnerCon... |
| `InstagramShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | instagram 短代码 - Instagram 帖子嵌入 用法: {{&lt; instagram post_... |
| `LiquidShortcodeParentView` | class | Content.Shortcodes | 3 | 父短代码上下文视图（Hugo .Parent 的 Liquid 等价） |
| `LiquidTemplateShortcode` | class : IShortcodeProcessor | Content.Shortcodes | 4 | Liquid 短代码：经 FluidTemplateRenderer 渲染 layouts/shortcodes/... |
| `ParamShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | param 短代码 - 获取页面参数 用法: {{&lt; param "paramName" &gt;}} 简化... |
| `ParsedShortcode` | class | Content.Shortcodes | 10 | 解析后的短代码 |
| `QrShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | qr 短代码（Hugo v0.144+ 内建）：把文本渲染成二维码图片。 |
| `RefShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | ref 短代码 - 内部链接引用（绝对路径） 用法: {{&lt; ref "posts/my-post.md" ... |
| `RelrefShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | relref 短代码 - 内部链接引用（相对路径） 用法: {{&lt; relref "posts/my-pos... |
| `ShortcodeDelimiterType` | enum | Content.Shortcodes | 2 | 短代码分隔符类型 |
| `ShortcodeLexer` | class | Content.Shortcodes | 1 | 短代码词法分析器 负责将输入文本分解为短代码令牌 |
| `ShortcodeNotFoundException` | class : Exception | Content.Shortcodes | 3 | 短代码未注册异常 对齐 Hugo 语义："template for shortcode %q not found"... |
| `ShortcodeParseResult` | class | Content.Shortcodes | 4 | 短代码解析结果 |
| `ShortcodeParser` | class | Content.Shortcodes | 3 | 短代码解析器 负责将令牌流解析为短代码树结构，支持嵌套短代码 |
| `ShortcodeProcessor` | class | Content.Shortcodes | 10 | 短代码处理器 负责解析和执行 Markdown 内容中的短代码 |
| `ShortcodeProcessorBase` | class : IShortcodeProcessor | Content.Shortcodes | 3 | 短代码处理器基类 提供通用的参数获取方法 |
| `ShortcodeRegistry` | class : IShortcodeRegistry | Content.Shortcodes | 6 | 短代码注册表实现 管理所有已注册的短代码处理器 |
| `ShortcodeToken` | class | Content.Shortcodes | 9 | 短代码令牌 |
| `ShortcodeTokenType` | enum | Content.Shortcodes | 4 | 短代码令牌类型 |
| `TemplateShortcode` | class : IShortcodeProcessor | Content.Shortcodes | 4 | 模板驱动的用户短代码 从站点 layouts/shortcodes/&lt;name&gt;.html 加载 Sc... |
| `TweetShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | tweet 短代码 - Twitter 推文嵌入 用法: {{&lt; tweet user="username"... |
| `VimeoShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | vimeo 短代码 - Vimeo 视频嵌入 用法: {{&lt; vimeo video_id &gt;}} |
| `YoutubeShortcode` | class : ShortcodeProcessorBase | Content.Shortcodes | 3 | youtube 短代码 - YouTube 视频嵌入 用法: {{&lt; youtube video_id &g... |
| `OutputDirectoryEnsurer` | class | IO | 2 | 输出目录确保器（构建级缓存，见类型头注释） |
| `AssetFile` | record struct | Models | 8 | 资源文件的只读记录结构 |
| `AssetType` | enum | Models | 9 | 资源类型枚举 |
| `BuildError` | record struct | Models | 8 | 构建错误 |
| `BuildOptions` | class | Models | 19 | 构建选项 |
| `BuildResult` | class | Models | 8 | 构建结果 |
| `BuildWarning` | record struct | Models | 5 | 构建警告 |
| `CascadeConfig` | class | Models | 3 | 级联配置 |
| `ContentFile` | record struct | Models | 8 | 表示一个内容文件的只读记录结构 使用 ReadOnlyMemory 避免内存分配 |
| `ErrorSeverity` | enum | Models | 4 | 错误严重程度 |
| `FrontMatter` | class | Models | 25 | Front Matter 元数据 支持 YAML、TOML、JSON 格式 |
| `FrontMatterExtensions` | class | Models | 2 | FrontMatter 不可变拷贝辅助 |
| `FrontMatterFormat` | enum | Models | 3 | Front Matter 格式类型 |
| `ImageFormat` | enum | Models | 6 | 图像输出格式 |
| `ImageProcessingOptions` | record struct | Models | 8 | 图像处理选项 |
| `MenuEntry` | class | Models | 6 | 菜单项配置 |
| `MissingLayoutBehavior` | enum | Models | 2 | 缺失模板行为 |
| `ParsedContent` | class | Models | 9 | 解析后的内容 包含 Front Matter、HTML 内容和元数据 |
| `ProcessedAsset` | record | Models | 13 | 处理后的资源 |
| `ResizeMode` | enum | Models | 5 | 图像缩放模式 |
| `ModuleManager` | class : IDisposable | Modules | 7 | 模块管理器 - 管理主题和模块的安装、更新和依赖解析 供应链安全：版本锁定于 Flint.lock（含 SHA25... |
| `CommandInputValidator` | class | Security | 2 | 外部命令输入白名单校验 |
| `DevServer` | class : IDevServer, IDisposable | Server | 6 | 开发服务器 使用 Kestrel 提供 HTTP/2 支持和热重载功能 |
| `DevServerOptions` | class | Server | 14 | 开发服务器选项 |
| `FileWatcher` | class : IFileWatcher | Server | 5 | 文件监视器 使用 FileSystemWatcher 监听文件变化，支持防抖动处理 |
| `LiveReloadMessage` | class | Server | 5 | 热重载消息 |
| `LiveReloadNotifier` | class : ILiveReloadNotifier, IDisposable | Server | 11 | 热重载通知器 通过 WebSocket 通知浏览器刷新 |
| `LiveReloadScript` | class | Server | 1 | 热重载客户端脚本生成器 |
| `RecentUrlQueue` | class | Server | 3 | 容量受限的最近访问 URL 环形队列：满后覆盖最旧条目。 DevServer 在 HTTP 请求处理时记录浏览器实... |
| `DataFileLoader` | class | Site | 2 | 数据文件加载器 加载 data/ 目录下的 YAML/TOML/JSON 文件 |
| `FeedGenerator` | class | Site | 3 | Feed 生成器 生成 RSS 2.0 和 Atom 1.0 格式的订阅源 |
| `FeedOptions` | record | Site | 11 | Feed 生成选项 |
| `IncrementalBuilder` | class | Site | 2 | 增量构建器 追踪文件依赖关系，实现增量构建 |
| `MenuBuilder` | class | Site | 4 | 菜单构建器 构建多级嵌套菜单结构 |
| `OutputFormat` | record | Site | 1 | 输出格式定义：名称、媒体类型与输出文件形态 |
| `OutputFormats` | class | Site | 5 | 内置输出格式注册表与 kind → 输出格式解析。 当前消费点：home 的 RSS 输出开关（feed.xml/... |
| `PaginationService` | class | Site | 3 | 分页服务 提供分页逻辑和 URL 生成功能 |
| `Paginator` | class | Site | 12 | 分页器 |
| `RenderedPage` | class | Site | 3 | 渲染后的页面 |
| `SiteBuilder` | class | Site | 4 | 站点构建器（partial）：增量构建聚合 |
| `SiteBuilderOptions` | class | Site | 4 | 站点构建器选项 |
| `SitemapGenerator` | class | Site | 2 | Sitemap 生成器 生成符合 sitemap.org 规范的 XML 站点地图 |
| `SitemapOptions` | class | Site | 7 | Sitemap 生成选项 |
| `TaxonomyConfig` | class | Site | 4 | 分类配置 |
| `TaxonomyPageGenerator` | class | Site | 2 | 分类页面生成器 |
| `TaxonomyPageInfo` | class | Site | 12 | 分类页面信息 |
| `TaxonomyPageType` | enum | Site | 2 | 分类页面类型 |
| `TaxonomyService` | class | Site | 6 | 分类系统服务 管理标签、分类等分类法 |
| `TaxonomySortBy` | enum | Site | 3 | 分类排序方式 |
| `PageBundleType` | enum | Site.PageTrees | 4 | bundle 类型（判定规则对齐 Hugo pathparser.go） |
| `PageTree` | class | Site.PageTrees | 11 | 页面树 非线程安全：装配阶段单线程使用（与 Hugo 构建期写树持锁的模型一致）； 多语言扩展预留：将来 valu... |
| `PageTreeNode` | class | Site.PageTrees | 6 | 树节点 |
| `PageTreeWalker` | class | Site.PageTrees | 5 | 声明式遍历配置（语义对齐 Hugo NodeShiftTreeWalker，去掉语言维度） |
| `RadixTree` | class | Site.PageTrees | 5 | 紧凑基数树 插入/查询 O(k)（k=key 长度），前缀遍历按字典序，支持遍历中整子树剪枝。 语义参照 Hugo... |
| `BuiltinTemplateFunctions` | class | Templates | 3 | 内置模板函数 提供 80+ 个常用函数，语法兼容 Hugo 模板函数； 部分依赖页面索引/资源管线的 Hugo 函... |
| `CachedPageListFunction` | class : PageListFunctionBase | Templates | 1 | 无参确定性集合方法（ByXxx/Reverse）的调用结果缓存：函数实例随 LazyPageList 构造创建并跨... |
| `FileSystemResourceProvider` | class : ITemplateResourceProvider | Templates | 6 | 文件系统资源提供者：站点 assets/ 优先，主题 assets/ 按序回退 （与 SiteBuilder.Pr... |
| `FlintMemberAccessStrategy` | class : DefaultMemberAccessStrategy | Templates | 1 | 带 snake_case 映射的 Fluid 成员访问策略： word_count → WordCount 。 其... |
| `FlintTemplateOptionsBuilder` | class : TemplateOptionsBuilder | Templates | 0 | Flint 的 Fluid 模板选项构建器：为模板可见的模型类型预生成成员访问器 |
| `FluidBuiltinTemplateProvider` | class : IBuiltinTemplateProvider | Templates | 3 | Fluid 侧内置模板提供者：新站点（Fluid 原生）缺布局时的 Liquid 版兜底。 内容与 Scriban... |
| `FluidTemplateRenderer` | class | Templates | 15 |  |
| `GoDateFormat` | class | Templates | 4 | Go 用"参考时间"（ Mon Jan 2 15:04:05 MST 2006 ）表示日期布局，.NET 用占位符... |
| `HtmlAttributeEncoder` | class | Templates | 1 | HTML 属性值编码： &lt; &gt; &amp; " ' 五字符实体化。 用于引擎拼接的 src/srcse... |
| `HugoInfoView` | class | Templates | 5 | Hugo 常量信息视图（ hugo.Version / hugo.IsProduction 等）： Scriban... |
| `IBuiltinTemplateProvider` | interface | Templates | 2 | 内置模板提供者：按逻辑名取内置模板内容（无物理文件）。 Scriban 与 Fluid 各一套实现，查找方（渲染器... |
| `IRenderHookRenderer` | interface | Templates | 1 | render hook 渲染器：从 layouts/_markup/ 探测并装配链接/图片/标题/ 代码块钩子。默... |
| `IShortcodeRenderer` | interface | Templates | 1 | 短代码渲染器：把站点/主题短代码目录注册进短代码注册表。 默认实现（TemplateEngineRouter）按扩... |
| `ITemplateResourceProvider` | interface | Templates | 5 | 模板资源提供者（同步 IO，供 Scriban 函数直接调用） |
| `IndexerMemberAccessor` | class : MemberAccessor | Templates | 2 | C# 索引器的成员访问适配（ site.menus.main / site.taxonomies.categori... |
| `PageListFunctionBase` | class : IScriptCustomFunction | Templates | 8 | 集合方法基类：统一的 IScriptCustomFunction 样板 |
| `PageMarkupFunction` | class : Scriban.Runtime.IScriptCustomFunction | Templates | 8 | .Markup FORMAT （Hugo v0.146+）：按输出格式返回**内容渲染作用域**。 |
| `PageResourcesObject` | class : ScriptArray | Templates | 2 | 页面资源集合（Hugo .Resources）：派生自 ScriptArray 以便模板 直接迭代/计数，同时暴露... |
| `PageStoreObject` | class : ScriptObject, IFlintNonDataObject | Templates | 10 | 页面级可变暂存（Hugo .Scratch / .Store）。 以 ScriptObject 派生便于模板用 s... |
| `PageTemplateCandidates` | class | Templates | 1 | 页面模板候选链生成器（纯函数，无 IO；AOT 安全）。 输出顺序即查找优先级：靠前 = 更具体。每级内由 Tem... |
| `PageTemplateQuery` | record | Templates | 7 | 页面模板查询：页面感知候选链的输入（全部为页面自身特征，无外部状态）。 |
| `PagesByDateFunction` | class : CachedPageListFunction | Templates | 0 | 按日期升序（Hugo ByDate：旧→新，要新在前用 .Reverse） |
| `PagesByLastmodFunction` | class : CachedPageListFunction | Templates | 0 | 按最后修改升序（Hugo ByLastmod：旧→新，要新在前用 .Reverse） |
| `PagesByLengthFunction` | class : CachedPageListFunction | Templates | 0 | 按内容长度降序（Hugo ByLength） |
| `PagesByParamFunction` | class : PageListFunctionBase | Templates | 2 | 按指定参数排序（Hugo ByParam NAME） |
| `PagesByTitleFunction` | class : CachedPageListFunction | Templates | 0 | 按标题（忽略大小写、数字感知，Hugo 语义） |
| `PagesByWeightFunction` | class : CachedPageListFunction | Templates | 0 | 按权重升序（Hugo ByWeight）；等权重按**日期降序**破平（探针 v0.166： 等权 Jan/Feb... |
| `PagesGroupByDateFunction` | class : PageListFunctionBase | Templates | 2 | 按日期分组（Hugo GroupByDate FORMAT） |
| `PagesGroupByFunction` | class : PageListFunctionBase | Templates | 2 | 分组（Hugo GroupBy KEY）：返回 [{Key, Pages}]，按 key 排序 |
| `PagesIndexOfFunction` | class : PageListFunctionBase | Templates | 2 | 索引查找（Hugo IndexOf） |
| `PagesLimitFunction` | class : PageListFunctionBase | Templates | 2 | 取前 N（Hugo Limit N） |
| `PagesNextPrevFunction` | class : PageListFunctionBase | Templates | 2 | 取指定页在序列中的下/上一项（Hugo Next/Prev） |
| `PagesRelatedFunction` | class : PageListFunctionBase | Templates | 2 | 相关内容（Hugo .Related）：按默认关键词算法打分—— keywords(100) / date(100... |
| `PagesReverseFunction` | class : CachedPageListFunction | Templates | 0 | 反转顺序（Hugo Reverse） |
| `ReadingTimeView` | class | Templates | 4 | page.reading_time 的 Liquid 视图。Fluid 3 的 FluidValue.Create... |
| `RenderDependencyTracker` | class | Templates | 6 | 渲染期依赖收集：单个页面渲染过程中实际接触的依赖键集合。 键的形态：模板/部分的实际物理路径；站点数据访问为 da... |
| `ResourcesFilterFunction` | class : Scriban.Runtime.IScriptCustomFunction | Templates | 8 | 资源查询函数（IScriptCustomFunction，AOT 安全） |
| `ResourcesOp` | enum | Templates | 4 | 资源查询操作 |
| `SafeString` | record | Templates | 2 | 显式安全字符串（SafeString）：由 safeHTML / safe_html / safeJS 等过滤器返... |
| `ScribanBuiltinTemplateProvider` | class : IBuiltinTemplateProvider | Templates | 3 | Scriban 侧内置模板提供者（P2-1）：包住现有 ScribanTemplateRenderer.Built... |
| `ScribanTemplateRenderer` | class | Templates | 18 |  |
| `StoreFunction` | class : Scriban.Runtime.IScriptCustomFunction | Templates | 8 | Store API 的模板函数包装：单一实现按 op 分发（减少 8 个样板类）。 IScriptCustomFu... |
| `StoreOp` | enum | Templates | 8 | Store 操作类型 |
| `TemplateAssetTransforms` | class | Templates | 11 | 资产变换服务：css/js 编译打包压缩与资源派生（指纹/拼接/构造）。 全部静态无状态；外部 Sass CLI ... |
| `TemplateCandidate` | record struct | Templates | 1 | 候选级：一个逻辑模板名 + 是否允许 _default/ 兜底形态。 裸名会由 PageTemplateCandi... |
| `TemplateDescriptor` | record | Templates | 1 | 模板描述符：一个物理模板文件的匹配能力描述 （kind 匹配器 / 输出格式 / 所在根序 / 相对路径） |
| `TemplateEnginePolicy` | enum | Templates | 3 | 模板引擎策略（FLUID-MIGRATION-PLAN §一.3 引擎路由规则）： Auto：双轨路由—— .li... |
| `TemplateEngineRouter` | class | Templates | 23 |  |
| `TemplateEnvironmentInfo` | record | Templates | 8 | 模板环境信息（hugo.* 对象的取值来源）。 由构建入口按运行配置构造；未提供时用 Default（生产语义）。 |
| `TemplateLookup` | class | Templates | 8 | 模板加权查找器：扫描全部根目录（站点优先、主题按序）的模板文件， 按 (请求名, 输出格式) 解析为描述符，加权取... |
| `TemplateNotFoundException` | class : Exception | Templates | 3 | 模板未找到异常 |
| `TemplateParseException` | class : Exception | Templates | 3 | 模板解析异常 |
| `TemplateRenderException` | class : Exception | Templates | 4 | 模板渲染异常 |
| `TemplateResource` | class | Templates | 19 | 模板可访问的资源对象（Hugo Resource 子集）： Name/Title/ResourceType/Med... |
