# Flint 审计与优化方案（2026-12-09）

> 审计范围：`src/` 共 69,266 行。构建编排、内容管线、资产管线、页面树、聚合生成器、IO 层约 2 万行由主审计员逐个文件通读；模板层 37 个文件（约 2.4 万行）与配置/模块/服务/CLI 层由两个只读审计代理覆盖，关键断言已抽样一手复核（复核状态在缺陷表中标注）。
> 方法：不引用历史决策，以当前源码为准重新分析。缺陷按严重度分档；性能方案按结构性改造组织，单点 <3% 的操作不列入任务清单。
> 基线（同窗口 AOT，2026-12-09）：万页合成语料 2679ms（Hugo 0.172.0 同窗 4568ms，0.59x）；MDN 14.6k 页 4159ms（Hugo 4578ms，0.91x）；1000 页复杂主题增量 78.5ms；MDN 峰值内存 921MB。
> 纪律：每批 S1 基线快照、S2 单变量隔离、S3 反向验证；产物与主题矩阵逐字节对称是正确性硬门禁；性能收益必须经同机交错 A/B 实测后才写入文档与对外口径。

---

## 0 结论

### 0.1 四句话

1. 写盘仍是大头，但必须区分两类机制：`写盘跳过`（渲染完成后按产物哈希决定写不写，与 site 依赖无关，安全）与 `渲染跳过`（要求全站输入签名一致，只在无变化构建生效）。最大确定性杠杆是把已有 `output.blob` 写盘跳过默认开启，而不是渲染跳过。
2. 渲染跳过已移出本期：模板可访问全站页面集合、构建级共享 Store、`now()` 与计数器，单页输出严格依赖全站输入；且无变化构建仍省不了解析与逐页 stat，边际收益只有 300~500ms，与陈旧风险和签名工程不成比例。
3. 正确性风险集中在增量失效模型不完整：短代码、重命名、消失词条页、跨文件 import、config 目录都不在失效范围内。这既是缺陷，也是写盘跳过默认化与未来渲染跳过的前置条件，必须先修（方案 F）。
4. 模板层与页面对象层存在算法级缺陷：站点级不变量按页重算（祖先链 O(N²)、`.GetPage` O(N)、候选链每页三次、Fluid 资源变换无构建级缓存）。主题密集使用这些能力的站点会被放大到数倍，用构建期索引替代（方案 D）。

### 0.2 预期收益

| 场景 | 现状 | 目标 | 依据 |
| --- | --- | --- | --- |
| 万页小改构建（渲染照常，未变页免写盘） | 2679ms | 1000~1300ms | 写盘跳过默认化；解析与渲染仍全付 [推断] |
| 万页无变化构建 | 2679ms | 1000~1300ms | 本期不做渲染跳过（3.2 与 8.1），与上档同口径 |
| 万页首次构建 | 2679ms | 2300~2500ms | 渲染段与上下文段优化 20%~35% [推断] |
| 万页单文件增量 | 未测 | 250~450ms | 配置/data/i18n 快照与失效补全；现状由 B0.0 先测 [推断] |
| 图片重站重复构建 | 资产段数秒 | 接近 0 | 资产索引加资产写盘跳过 [推断] |
| 1000 页复杂主题增量 | 78.5ms | 50~70ms | 配置/data/i18n 快照与失效补全 [推断] |
| Liquid 站点含 Sass 的构建 | 每页一起 dart-sass 进程 | 每构建一次 | 构建级变换缓存 [事实路径，收益待测] |
| 主题密集 GetPage/Parent 的站点 | O(N²) 级 | O(N) 级 | 构建期站点索引（条件收益，不计入总表）[推断] |

### 0.3 已定裁决（2026-12-09）

| 裁决点 | 决定 | 理由 | 落地任务 |
| --- | --- | --- | --- |
| HTML 转义 | 本期不做全局上下文自动转义。分三层落地：引擎自行拼接 HTML 的位置强制转义；`safeHTML` 改为显式 SafeString 类型；新增 `security.autoEscapeTemplates` 严格开关（默认关，主题矩阵通过后再评估默认） | Go html/template 的上下文转义无法用 Scriban/Fluid 等价实现；全局实体转义会把 `.Content`、`inner` 等已渲染 HTML 二次转义，破坏主题兼容。真实注入面在引擎拼接的属性位（src/srcset/class），先全部封死 | B0.4 |
| 输出索引 | 本期只做写盘跳过默认化：`--cache` 默认开启；跳过前同时校验产物存在与 mtime/size；`.flint-cache/` 自包含 `.gitignore`，watcher 排除该目录。渲染跳过硬性移出本期 | 写盘跳过与 site 依赖无关，是确定性收益；渲染跳过受全站输入签名约束，无法省解析与逐页 stat，边际收益仅 300~500ms，与陈旧风险和签名工程不成比例 | B3.1 至 B3.3 |
| static 语义 | static/ 原样拷贝，assets/ 才走处理管线；默认不再重编码 static 图片。配置 `build.optimizeStaticImages=true` 显式恢复旧行为 | 对齐 Hugo 的 static 语义；拷贝成本远低于解码重编码；默认产物可预测。依赖自动图片优化的站点有显式开关 | B1.6、B2.5 |

---

## 1 缺陷清单

### 1.1 P0（安全 / 数据外泄）

| ID | 位置 | 问题 | 状态 |
| --- | --- | --- | --- |
| D01 | `src/Flint.Cli/Handlers/DeployHandler.cs:132,201,216,238-240,281-283,414-424` | 子进程参数用字符串插值拼接，`ProcessStartInfo.Arguments` 按引号分词。`remoteUrl` 来自仓库 `.git/config`，bucket 来自 `^s3://(.+)$` 捕获。恶意仓库 origin 含 `--upload-pack=<cmd>` 时构成参数注入 | 一手复核 [事实] |
| D02 | `src/Flint.Core/Site/SiteBuilder.Incremental.cs:109-112,370-400,461-505`、`src/Flint.Core/Server/DevServer.cs:340-382` | `config/_default/*` 与 `i18n/**` 不匹配全局 identity，落入 `assetChanges` 被当资源写入输出根。`public/config/_default/params.toml`、`public/i18n/*.yaml` 会随部署外发；同时这些变更不使配置与翻译生效 | 一手复核 [事实] |
| D03 | `src/Flint.Core/Templates/TemplateAssetTransforms.cs:186,206-235`、`TemplateResourceScribanAdapter.cs:52`、`FluidHugoFilters.cs:39-53` | 进程级静态可变状态：`ImageTransformCache` 键不含 baseUrl 且无上限；`AttachImageOps`、`_builtinWhere` 等静态槽位绑定到最后构造的渲染器。同进程多站点会互相串写产物与链接前缀 | 一手复核 [事实] |

### 1.2 P1 正确性

| ID | 位置 | 问题 | 状态 |
| --- | --- | --- | --- |
| D04 | `src/Flint.Core/Abstractions/ITemplateRenderer.cs:684-742` | `PageContext.Clone` 漏拷 `ExplicitSummary` 与 `Translations`。分页第 2 页起 `.IsTranslated` 恒 false、语言切换链接消失、`.Params.summary` 回落为空 | 一手复核 [事实] |
| D05 | `src/Flint.Core/Site/SiteBuilder.Incremental.cs`（无 `RegisterSiteShortcodes` 调用） | 增量构建不重注册短代码，且短代码在解析期展开，已解析内容不重跑。watch 下修改 `layouts/shortcodes/**` 不生效，直到重启 | 一手复核 [事实] |
| D06 | `src/Flint.Core/Server/DevServer.cs:288-289`、`Abstractions/ISiteBuilder.cs:127` | `FileChangeEvent.OldPath` 被填充但从未消费。重命名后旧树节点与旧产物残留，站点同时存在新旧两页 | 一手复核 [事实] |
| D07 | `src/Flint.Core/Site/SiteBuilder.Incremental.cs:225-252,347-351` | 删除最后一篇带某 tag 的文章后，term 页与空目录不删除；内容缩减导致分页页减少时旧 `/page/N/` 不清理 | 一手复核 [事实] |
| D08 | `src/Flint.Core/Assets/AssetPipeline.cs:106`、`SassCompiler.cs`、`JavaScriptBundler.cs` | 持久缓存键只含入口文件内容哈希，不含 `@import`/`import` 依赖。改 `_variables.scss` 后主 CSS 命中旧缓存。`DiskAssetCache` 默认启用，默认构建即可复现 | 一手复核 [事实] |
| D09 | `src/Flint.Core/Site/SiteBuilder.Output.cs:80-90` | 注释声明同路径 static 胜，实现先收集 assets，`TryAdd` 先到先得，实际 assets 胜 | 一手复核 [事实] |
| D10 | `src/Flint.Core/Assets/ImageProcessor.cs:45-139` | `ProcessImages` 默认 true，static/ 下 png/jpg 全量解码后重编码（JPEG 固定 4:4:4、quality 85）。Hugo 的 static 是原样拷贝，画质、体积与首次构建成本都偏离语义 | 一手复核 [事实] |
| D11 | `src/Flint.Core/Site/SiteBuilder.Tree.cs:1248,1348`、`PageTree/PageTree.cs:238-268` | 多语言两处缺陷：`.Section` 用带语言前缀的 relPermalink 取首段，得到语言码；`_index.<lang>.md`/`index.<lang>.md` 不剥语言后缀，不被识别为 branch/leaf bundle，语言版 section 页 kind=page、bundle 资源丢失 | 一手复核 [事实] |
| D12 | `src/Flint.Core/Configuration/ConfigParser.cs:216-260` | 配置键只认 camelCase 与全小写两种拼写，`BaseURL`、`BuildDrafts` 静默回落默认值，无警告 | 一手复核 [事实] |
| D13 | `src/Flint.Core/Configuration/ConfigMerge.cs:20-31`、`SharedYaml.cs:79-115` | 根层字典是 `Dictionary<string,object>`，嵌套值是 `Dictionary<object,object?>`，深合并类型检查不命中，目录式配置嵌套段退化为浅覆盖 | 一手复核 [事实] |
| D14 | `src/Flint.Core/Configuration/SharedYaml.cs:114`、`ConfigParser.cs:283-293` | VYaml 标量一律按字符串返回；布尔只认 true/false，`yes/on/off` 静默 false；params 中 `weight: 5` 变字符串 | 一手复核 [事实] |
| D15 | `src/Flint.Core/Server/DevServer.cs:221-240` | mass edit 风暴窗口内 `continue` 且无尾随补偿。最后一次改动落在节流窗口内且之后无事件时永不构建 | 一手复核 [事实] |
| D16 | `src/Flint.Core/Server/LiveReloadNotifier.cs:337-339`、`DevServer.cs:294-298` | CSS 消息携带绝对文件路径，前端用 `link.href.includes(path)` 匹配 URL，永不命中。改 CSS 不热替换也不整页刷新，绝对路径被广播进浏览器 | 一手复核 [事实] |
| D17 | `src/Flint.Core/Site/SiteBuilder.Render.cs:375`、`MenuBuilder.cs:56-93` | `Build()` 无参调用，`IsActive` 恒 false，菜单高亮不可用 | 一手复核 [事实] |
| D18 | `src/Flint.Core/Site/PermalinkEngine.cs:137-139` | `:section/:sections` 硬编码 `p.Equals("content")`，配置 `contentDir = "docs"` 时展开为空，permalink 塌陷并可互相覆盖 | 一手复核 [事实] |
| D19 | `src/Flint.Core/Configuration/Translations.cs:36-58` | 候选文件按配置键原拼写查盘，Linux 大小写敏感 FS 下 `zh-CN` 配置找不到 `zh-cn.yaml`，精确语言文件漏载 | 一手复核 [事实] |
| D20 | `src/Flint.Core/Configuration/EnvironmentOverrides.cs:73-108,139-171` | 探测表列 `Flint_BASE_URL` 等下划线变体，读取端只查 `BASEURL`，按探测表拼写设置的环境变量静默失效；无覆盖时 24 次查询后仍全表枚举 | 一手复核 [事实] |
| D21 | `src/Flint.Core/Templates/FileTemplateLoader.cs:218-219` | 未命中返回主根拼接路径，`Load` 随后抛 `FileNotFoundException`。带上下文缺失 partial 使整页失败，单参形态却走 catch 降级 | 一手复核 [事实] |
| D22 | `src/Flint.Core/Modules/ModuleManager.cs:189,409-412,811,894-920` | lockfile 原样写入含凭据的 git URL；更新先删后拷非原子；`.git` 前缀判定误伤 `.github`；lockfile 各处独立读写，并发 `mod get` 后写覆盖先写 | 代理报告 [待复核] |
| D23 | `src/Flint.Core/Templates/ScribanTemplateRenderer.cs:2353-2360`、`FluidTemplateRenderer.cs:174-214` | 两个引擎默认都不做 HTML 转义，`safeHTML` 是恒等字符串，与 Hugo 的上下文转义不一致。多人投稿、data 文件、外部抓取内容进入标题或属性时构成注入面 | 一手复核 [事实]，已裁决见 0.3：不做全局自动转义，改拼接点转义与严格开关 |
| D24 | `src/Flint.Core/Server/DevServer.cs:169-173,391,676-698` | 初始构建失败仍启动服务器；`--port 0` 与非法 host 校验缺失，错误不指向根因 | 代理报告 [待复核] |
| D41 | `src/Flint.Core/Server/DevServer.cs:203`、`src/Flint.Core/Server/FileWatcher.cs:58-66` | FileWatcher 监听整棵源树，事件过滤只排除输出目录。默认开启 `.flint-cache/` 后，构建写缓存 blob 会触发新的构建事件，形成反馈循环。当前 `--cache` 默认关闭，风险潜伏 | 一手复核 [事实]，默认开启缓存前必修 |
| D42 | `src/Flint.Core/Site/SiteBuilder.Output.cs:512-527` | 写盘跳过只校验 `File.Exists` 与索引哈希，不校验产物 mtime/size。产物被外部改坏后仍然存在，跳过会保留坏文件。默认开启写盘跳过后成为常态风险 | 一手复核 [事实] |

### 1.3 P1 性能结构

| ID | 位置 | 问题 | 状态 |
| --- | --- | --- | --- |
| D25 | `src/Flint.Core/Templates/ScribanTemplateRenderer.Objects.cs:487-528` | `ContainerChain()` 每页首次访问 `.Parent/.Ancestors` 时全站 `Where` 扫描，N 页即 O(N²) | 结构已确认 [事实] |
| D26 | `src/Flint.Core/Templates/ScribanTemplateRenderer.Objects.cs:1606-1665` | `.GetPage` 每次调用线性扫描全量页面并重建 base 前缀 | 结构已确认 [事实] |
| D27 | `src/Flint.Core/Templates/TemplateEngineRouter.cs:180-195`、两个渲染器的 `RenderPageAsync` | auto 路由每页三次构建模板候选链，每次含 List、HashSet 与 10~15 个候选串 | 调用链已确认 [事实] |
| D28 | `src/Flint.Core/Templates/FluidResourceFilters.cs:404` | Fluid 侧 `css_sass`/`js_build` 直接调 `TemplateAssetTransforms`，无构建级缓存，每个引用页面起一次 dart-sass 进程 | 调用点已确认 [事实] |
| D29 | `src/Flint.Core/Templates/TemplateResourceFunctions.cs:4134-4147` | 资源登记用全局锁加 O(n) 去重扫描，并行渲染在单锁上串行，且 3k 产物站点约 4.5M 次字符串比较 | 代理报告 [待复核] |
| D30 | `src/Flint.Core/Templates/TemplateAssetTransforms.cs:206-235`、`TemplateResourceFunctions.cs:984-1022` | 图片变换每次调用先全量读盘再 SHA-256，命中缓存也照付。5MB 图片被 50 页引用即 250MB 读盘与哈希 | 一手复核 [事实] |
| D31 | `src/Flint.Core/Templates/ScribanTemplateRenderer.cs:388-392,2043-2047` | 模板首次加载即清空 `_partialResultCache` 与 `_storeUseCache`，首轮并行渲染反复丢弃重算 | 清理点已确认 [事实] |
| D32 | `src/Flint.Core/Templates/PageListFunctions.cs`、`LazyPageList` 构造 | 每次筛选结果新建约 30 个成员与 8 个函数对象的页面包装，每页数十次筛选即数百次字典写入 | 代理报告 [待复核] |
| D33 | `src/Flint.Core/Templates/TemplateResourceFunctions.cs:620-651,157-198` | `ExecuteAsTemplate` 每次调用重新 Parse；`ByType/Match` 每次全索引探型或正则匹配 | 代理报告 [待复核] |
| D34 | `src/Flint.Core/Site/SiteBuilder.Render.cs:477-490` | 渲染批次 `Chunk(20)` 批内串行，长尾页拖住整批，并行度实际只有批级 | 一手复核 [事实] |
| D35 | `src/Flint.Core/Site/SiteBuilder.Tree.cs:588-751`、`PageTree/RadixTree.cs:267-284` | 每构建全量重建 PageContext：两次全排序、每页 TOC 强制渲染、bundle 目录枚举、Section 两次 Split；树 walk 每节点拼接键字符串 | 一手复核 [事实] |
| D36 | `src/Flint.Core/Site/TaxonomyService.cs:137,223-245` | 每个 term 计算两次 slug（两条正则），同词条重复计算；每分类全量遍历页面 | 一手复核 [事实] |
| D37 | `src/Flint.Core/Site/FeedGenerator.cs:288-297` | 每个列表页 feed 都对其页面集合 `OrderByDescending`，而输入已按日期降序；列表页多时 O(L×K log K) | 一手复核 [事实] |
| D38 | `src/Flint.Core/Site/HtmlOutputNormalizer.cs:42-53` | 每页两遍正则全扫描（含注释页），可改手写线性扫描 | 一手复核 [事实] |
| D39 | `src/Flint.Core/Server/DevServer.cs:271-283`、`SiteBuilder.Incremental.cs:63-66` | serve 每次事件都重新解析全部配置；data 与 i18n 也每次全量重读 | 一手复核 [事实] |
| D40 | `src/Flint.Core/Content/ContentCacheStore.cs:180-242` 与 `SiteBuilder.Tree.cs:329-359` | `--cache` 下任何一次文件保存都重写全部内容 blob（命中条目也重新写入），万页站点达 MB 级 | 一手复核 [事实] |
| D43 | `src/Flint.Core/Site/SiteBuilder.Output.cs:569-586` | 资产产物（图片、字体、CSS、JS）没有写盘跳过，`WriteOutputAsync` 每次全量写。资产索引只优化处理，不优化写盘，图片重站重复构建仍要全量复制 | 一手复核 [事实] |

### 1.4 P2 精选

`ThemeNames` 每次访问 Split 分配；`MenuBuilder` 用 `StartsWith` 无段边界；`PaginationService` 每页 `Skip/Take` 从头迭代；`DataFileLoader` 目录枚举无序、三格式大小写语义不一；DevServer 静态服务缺 Range/Last-Modified/Cache-Control；LiveReload 全局串行广播且每客户端分配 CTS；FileWatcher 监听整棵源树无忽略、unbounded channel 无合并；`_lookupProjectionCache` 与 `IncrementalBuilder` 反向依赖只增不减；`ConfigLoader` 目录式配置 `IOException` 静默跳过、`SaveAsync` 非原子；`ConfigValidator` 语言正则过严；`Translations` TOML 错误静默；`ModuleManager` GitHub API 无 token 限流；`PaginationService` 除零边界；`ConfigNormalizer` 嵌套 TomlArray 未递归归一。

---

## 2 目标架构

```mermaid
flowchart LR
    subgraph Inputs[输入指纹]
      C[config]
      D[data]
      I[i18n]
      T[templates]
      M[content]
      A[assets]
    end

    subgraph Snapshot[BuildSnapshot 不可变快照]
      Tree[PageTree]
      PCs[PageContext[]]
      Tax[TaxonomyIndex]
      Site[SiteContext]
    end

    subgraph Indexes[构建级索引]
      TPI[TemplatePlanIndex]
      PSI[PageSiteIndex]
      AI[AssetIndex]
      OI[OutputWriteIndex + RenderIndex]
    end

    subgraph Pipeline[构建管线]
      Parse[解析]
      Render[渲染 RenderUnit 队列]
      Write[写盘]
    end

    Inputs -->|mtime+size+hash 差分| Snapshot
    Snapshot --> TPI
    Snapshot --> PSI
    A --> AI
    TPI --> Render
    PSI --> Render
    AI --> Write
    Snapshot -->|依赖签名| OI
    OI -->|命中跳过| Render
    OI -->|命中跳过| Write
```

### 2.1 四层索引

| 索引 | 键 | 值 | 生命周期 | 解决的问题 |
| --- | --- | --- | --- | --- |
| TemplatePlanIndex | 页面 kind/layout/type/section/taxonomy/format 五元组 | 渲染器 + 物理路径 + 依赖闭包 | 构建级，模板 mtime 签名失效 | D27，候选链每页三次 |
| PageSiteIndex | 归一化路径、kind+name、parent/ancestor、tag | PageContext 或链 | 构建级 | D25、D26、`.Related` |
| AssetIndex | 源路径 | mtime、size、源哈希、产物路径、产物哈希、产物 mtime+size | 持久化（默认开启） | D30、D08、D43、重复构建资产段 |
| OutputWriteIndex | 页面 RelPermalink + 格式 | 产物哈希、产物 mtime+size | 持久化（默认开启） | 未变页免写盘，并校验产物未被外部修改（D42） |

### 2.2 失效矩阵

| 变更源 | 模板计划 | 页面集合 | 分类 | 资产 | 输出 |
| --- | --- | --- | --- | --- | --- |
| 内容正文 | 不变 | 该页重建 | 签名比对，一致则跳过 | 不变 | 该页 + 列表页重产 |
| 内容 tags/日期/标题 | 不变 | 该页重建 | 受影响词条重产，消失词条删除 | 不变 | 同上 + term 页 |
| 模板布局/partial | 依赖反查失效 | 受影响页+列表页 | 模板变化时重产 | 不变 | 受影响页 |
| 短代码/hook | 重注册 | 含该短代码的页重解析 | 受影响词条 | 不变 | 受影响页 |
| 配置目录/i18n/data | 全失效 | 全量 | 全量 | 不变 | 全量 |
| 资产源 | 不变 | 不变 | 不变 | 该条失效 | 处理后写盘 |
| 模板使用 now/Store/计数器 | 不变 | 不变 | 不变 | 不变 | 本期全量渲染，无跳过；未来渲染跳过时按页标记非确定 |
| 输出被外部修改 | 不变 | 不变 | 不变 | 不变 | mtime/size 不符即重写 |

---

## 3 优化方案

### 3.1 方案 A：构建快照与精确失效

现状：`BuildAsync` 每轮从配置开始全量重来；`IncrementalBuildAsync` 复用页面树，但每轮全量重建 PageContext；serve 每事件重解析配置、重读 data 与 i18n（D39）。

改法：

1. 引入 `BuildSnapshot` 不可变对象，持有配置、data、i18n、PageTree、PageContext 数组、TaxonomyIndex、SiteContext。
2. 构建入口先算六类输入指纹（config、data、i18n、templates、content、assets），与上轮快照比对，只重建失效子模型。
3. **PageContext 增量重建不列入本期**（原方案 A2 降级为可选，见 8.1）。旧画像显示页面上下文段仅 1.8%~2.5%，万页约 60~130ms；而 section 的 Pages 桶、cascade、派生日期、翻译配对、taxonomy 都依赖全站，要做到语义等价几乎等于重算。保留全量重建，把优化集中在配置、data、i18n、模板计划四个低风险快照上。
4. TOC 与 bundle 资源改惰性（方案 E），与快照解耦。
5. serve 的 BuildOptions 携带 `PreloadedConfig`，配置由 watcher 事件驱动失效。

取舍：不选"在增量函数里继续加条件分支"，因为现有增量入口没有模型概念，条件分支会扩散；但也不选"全模型增量"，因为 PageContext 增量在现有数据下不划算。快照只覆盖固定成本项。

收益：增量 78.5ms → 45~65ms [推断]；serve 每事件去掉配置解析、data 与 i18n 重读。全量 CLI 构建为一次性进程，快照无跨进程收益，收益只在 serve 与同进程多次构建成立。

风险：配置快照必须与 `IsGlobalChange` 的失效判定严格同源，否则会出现改了配置不生效；PageContext 全量重建保留，风险面小。

### 3.2 方案 B：写盘跳过默认化

现状：默认构建每次写全部页面；`--cache` 默认关闭。渲染跳过已在第三轮论证中移出本期（理由见本节末与 8.1）。

改法：

1. `output.blob` 已在渲染完成后按产物内容哈希决定是否写盘，与 site 依赖无关。默认开启：`CachePath` 默认 `.flint-cache/`，`--no-cache` 与 `build.cache=false` 关闭。
2. 跳过条件补 mtime/size 校验（D42）：索引条目记录产物写入后的 mtime 与 size，跳过前同时比对，外部改坏或替换的产物会被重写。
3. `.flint-cache/` 写入自包含 `.gitignore`（内容 `*`），不修改站点根 `.gitignore`。
4. `FileWatcher` 与 `DevServer` 排除 `.flint-cache/`，与输出目录同口径。现行实现只排除输出目录（`DevServer.cs:203`），默认开启缓存后构建写缓存会触发监视事件，形成构建反馈循环（D41 [事实]）。
5. `--clean` 时绕过写盘跳过但保留索引；索引损坏、版本不符、跨站点误用时整站回退全量写盘。
6. 内容 blob 的增量写（D40）同批处理，避免每次保存都重写全部内容。

收益：小改构建中未变页免写盘，总时间 2679 → 1000~1300ms [推断]。解析与渲染仍全付，这是本方案的边界。

渲染跳过为什么移出本期：无变化构建仍要扫描、解析（内容缓存只省 IO 不省解析）、构建页面上下文、逐页 `File.Exists`（万页 10k 次 stat 约 400ms），跳过渲染只能再省 300~500ms。而保证它不陈旧需要全站签名、`now`/Store/`site.BuildDate` 检测与 9 条失效测试。收益与风险、工程量不成比例。需要更快无变化构建的场景走 8.5 的"持久化解析结果与渲染结果"候选，那是另一个量级的工程。

取舍：不选"让渲染跳过覆盖小改构建"。模板对全站数据的访问面无法低成本精确追踪，Hugo 的 fast render 在 serve 下也接受近似；Flint 的默认构建不接受近似。本期只做与 site 依赖无关的写盘跳过。

### 3.3 方案 C：资产索引与 static 直通

改法：

1. `AssetIndex` 记录 `path → (mtime,size,hash,outputPath,outputHash)`，mtime+size 命中直接复用产物，跳过读文件与 SHA256。
2. static/ 直通原样拷贝（按 mtime+size 跳过），assets/ 才走处理管线；默认取消 static 图片重编码，`build.optimizeStaticImages=true` 显式恢复旧行为（0.3 裁决）。
3. 处理缓存键加入依赖摘要。Sass 不依赖 `@import` 静态扫描（动态 import、变量路径、includePaths 嵌套使其不可靠），改用入口内容加源目录与 includePaths 下全部 `.scss/.sass` 的 `(path,mtime,size)` 聚合哈希；JS 用 esbuild metafile 输出的依赖清单；键含 Flint 版本；图片变换缓存改为构建级实例，键含 baseUrl。
4. Fluid 侧资源变换接入同一构建级缓存。
5. `--minify` 语义明确为不作用于 static（对齐 Hugo：static 原样发布），assets 仍按管线压缩。依赖 static 压缩的站点显式开启对应处理开关。
6. 资产产物写盘跳过（D43）：`WriteOutputAsync` 对每个资产先查 AssetIndex，源 mtime+size 与产物索引一致、目标文件存在且 mtime/size 一致时跳过写入。与页面写盘跳过共用同一套 mtime/size 校验口径（D42）。

取舍：不选"继续优化图片编码器"。编码成本（约 100ms/张）远高于拷贝，且 Hugo 的 static 语义本就是拷贝。不选"@import 文本扫描"，因为漏检一次就会产出陈旧 CSS，目录级 mtime 聚合保守但正确。资产索引必须同时覆盖处理与写盘，否则图片重站只是少了解码，仍要全量复制。

收益：图片重站重复构建资产段（处理加写盘）-80%~95%；首次构建 static 图片成本从解码重编码降为拷贝；Liquid 站点 Sass 从每页一进程降为每构建一次 [推断]。

### 3.4 方案 D：渲染管线与站点索引

改法：

1. 去掉 `Chunk(20)` 批内串行，改为 `RenderUnit`（页面 × 输出格式）逐单元并行，home 串行段保留。
2. `TemplatePlanIndex` 缓存 query 形状到渲染计划，候选链每页只解析一次。
3. `PageSiteIndex` 构建期建 path→page、kind+name→page、parent/ancestor 链、base 前缀、tag 倒排；`.GetPage`、`.Parent`、`.Related` 降为查表。
4. 页面对象改为共享成员原型加每页稀疏差异，去掉每页 30~60 次字典写入。
5. 资源登记改 `ConcurrentDictionary<RelPermalink, TemplateResource>` 覆盖写，删除全局锁与 O(n) 去重。
6. render hook 的 stub 全局表做成构建级不可变单例；Liquid hook 提供同步入口。

取舍：不选"继续给单页结果加缓存"。O(N²) 与 O(N) 的按页扫描无法靠缓存救，必须把站点级不变量前移到构建期。

收益：渲染段 -25%~45% [推断]；主题密集 GetPage/Parent 的站点改善可达数量级。

### 3.5 方案 E：解析与微结构

| 项 | 改法 | 预期 |
| --- | --- | --- |
| FrontMatter 快速路径 | 结构块改为缩进感知跳过，不再因自定义 params 整段回退 VYaml | 解析段 -20%~40% |
| HtmlOutputNormalizer | 手写线性扫描替代两遍正则 | 每页省 0.1~0.5ms |
| RadixTree walk | 路径栈替代逐节点 `key + child.Prefix` | 每构建 4~5 次全树 walk 分配归零 |
| NormalizeKey | 扩展名数组提为静态字段；DepthOfKey 数斜杠 | 增量路径每文件多次调用分配归零 |
| MergeAncestorCascades | cascades 为空时早退 | 万页省 1 万次 Split 与 3 万次拼接 |
| TOC 与 bundle 资源 | 首次模板访问时惰性生成 | 上下文段 -30%~50% |
| 分类 | term→slug 记忆化，手写 slug 化替代两条正则；feed 复用已排序列表 | 分类与聚合段 -30%~50% |
| 写盘校验 | 相对路径段校验替代两次 GetFullPath | 写盘段 -1%~3% |
| 内容 blob | 增量更新条目，不重写全量 | `--cache` 保存路径从 MB 级降到变化量 |

### 3.6 方案 F：失效语义补全

1. 短代码与 render hook 注册进依赖图；变更时重注册并重解析受影响内容；`layouts/shortcodes/**`、`config/**`、`i18n/**` 纳入全局 identity 且从资产集合剔除。
2. `Renamed` 事件把 `OldPath` 一并传入增量构建。
3. 增量结束时清理消失词条的 term 页、缩减的分页页、空目录链。
4. mass edit 增加尾随补跑（dirty 集合加窗口结束定时器）。
5. CSS 热更新消息改传站点相对 URL。
6. 配置键归一化为一次 OrdinalIgnoreCase 字典；YAML 标量按 schema 推断类型；深合并统一递归归一化。
7. 缓存目录从监视与资产收集中剔除：`FileWatcher` 排除 `.flint-cache/`，增量路径把缓存目录排除在内容扫描与资产集合之外。否则默认开启缓存后形成构建反馈循环（D41）。

这一组同时是正确性修复与输出索引的地基，排在最前。

### 3.7 安全与兼容裁决落地

三项裁决（详见 0.3）在方案中的落点：

| 裁决 | 落点 | 默认值 | 回退路径 |
| --- | --- | --- | --- |
| HTML 转义分层 | B0.4：拼接点强制编码、SafeString 显式类型、`security.autoEscapeTemplates` 严格开关 | 严格开关 false（保持现有主题兼容） | 关闭严格开关即回现状；拼接点修复不提供关闭 |
| 输出索引默认开启 | B3.1 至 B3.3：写盘跳过默认化与索引完整性 | 开启 | `--no-cache`、`build.cache=false` |
| static 原样拷贝 | B1.6、B2.5：static 直通与产物校验 | 直通 | `build.optimizeStaticImages=true` |

转义不做全局自动化的原因：两个模板引擎都没有 Go html/template 的上下文分析能力，全局实体转义会把 `.Content`、`inner`、`params.html` 等已渲染 HTML 二次转义，破坏 21 主题的产物对称。拼接点转义覆盖了引擎自己生成属性的位置，这些位置是确定性注入面，修复不改变主题行为。

---

## 4 任务清单

规模：S ≤0.5 天，M 1~2 天，L 3~5 天（单人，含测试）。

### 4.0 批次总览

| 批次 | 主题 | 任务数 | 里程碑验收 |
| --- | --- | --- | --- |
| B0 | 画像重测、安全与数据正确性（P0） | 7 | 阶段画像落盘；deploy 注入用例不再拆分参数；增量不再发布 config/i18n；多站点隔离测试绿 |
| B1 | 正确性 P1 | 13 | 每项配锁定测试（修复前红、修复后绿）；主题矩阵对称不回退 |
| B2 | 资产索引、写盘跳过与 static 直通 | 7 | 图片站二次构建资产段 ≤10% 首次；改 partial 后 CSS 必变 |
| B3 | 写盘跳过默认化 | 3 | 小改构建万页 ≤1300ms；监视模式无反馈循环；产物逐字节一致 |
| B4 | 渲染管线与站点索引 | 7 | 渲染段 -25% 以上；21 主题矩阵对称；三主题产物哈希一致 |
| B5 | 解析与微结构 | 8 | 解析基准与上下文段达到目标；分配计数下降 |
| B6 | 快照与 serve | 4 | 增量 45~65ms；serve 改配置/data 即刻生效 |
| B7 | 文档与口径 | 3 | README/USAGE/perf-budgets 三方一致 |

依赖主链：B0（含画像重测）与 D41 → B3.1；B2 只依赖 B0.0；B4 与 B5 可独立并行；B6 依赖 B1 完成；B7 最后。性能线不再被 B1 阻塞（第三轮修正，见 8.1）。三轮论证后总 52 项：原 54 项砍掉 PageContext 增量、页面对象原型、渲染跳过与失效门禁，新增资产写盘跳过与画像重测。

### 4.1 B0 画像重测、安全与数据正确性

- [ ] **B0.0 阶段画像重测**（S）依赖：无
  - 改动：用当前二进制跑万页与 MDN 各三轮 `FLINT_TRACE_PHASES=1`，记录写盘、渲染、解析、扫描、上下文、分类各段耗时与占比，落盘到 `benchmarks/`。
  - 验收：两语料各三轮数据入库；后续批次的收益以本轮数字为相对基线；若写盘占比低于 50%，B3 的收益目标按比例重算。

- [ ] **B0.1 deploy 参数注入修复**（S）依赖：无
  - 改动：`DeployHandler.cs` 的 `RunCommandAsync` 改收 `IReadOnlyList<string>` 并写 `ArgumentList`；remoteUrl 过 `Uri` 校验 scheme/host；S3 bucket 限白名单字符。
  - 验收：新增用例覆盖含引号与 `--upload-pack=` 的 origin，参数不被拆分；`deploy gh-pages` 正常路径回归通过。
- [ ] **B0.2 config/i18n 不进资产集合**（M）依赖：无
  - 改动：`SiteBuilder.Incremental.cs` 的 `assetChanges` 排除 `config/**`、`i18n/**`、主题同名目录；`IsGlobalIdentityPath` 与 `DevServer.IsGlobalChange` 同步纳入。
  - 验收：修改 `config/_default/params.toml` 后 `public/` 不出现该文件；配置值在页面生效；新增锁定测试两条。
- [ ] **B0.3 进程级静态可变状态实例化**（M）依赖：无
  - 改动：`ImageTransformCache` 改渲染器实例缓存且键含 baseUrl；`AttachImageOps` 与 `_builtinWhere` 改为随实例传递。
  - 验收：同进程两站点并行构建，各自 `GeneratedResources` 与链接前缀互不串写；集成测试新增多站点隔离用例。
- [ ] **B0.4 HTML 转义分层落地**（M）依赖：0.3 已裁决
  - 改动：引擎自行拼接 HTML 的位置（`NamespacedFunctionImplementations` 的 code class、`FluidResourceFilters` 的 img src/srcset、render hook 输出的属性）统一走 HTML 编码 helper；`safeHTML` 改为显式 SafeString 类型；新增 `security.autoEscapeTemplates` 严格开关（默认 false），开启时普通字符串做 HTML 实体转义、SafeString 原样输出。
  - 验收：`alt`/`title`/`src` 含 `<>"'&` 与 `" onerror=` 时被编码；默认模式产物与现状一致；严格开关开启后 21 主题矩阵差异清单入库（不阻塞默认路径）。
- [ ] **B0.5 模块 lockfile 脱敏**（S）依赖：无
  - 改动：写入前剥离 URL userinfo；`mod list` 展示同口径。
  - 验收：含 token 的 URL 安装后 lockfile 不含凭据。
- [ ] **B0.6 模块安装原子化**（M）依赖：无
  - 改动：先复制到临时目录再原子换入；`.git` 判定改为精确段比较。
  - 验收：模拟复制失败后旧版本仍在；`.github` 目录不被过滤。

### 4.2 B1 正确性 P1

- [ ] **B1.1 Clone 全字段**（S）依赖：无
  - 改动：`PageContext.Clone` 补 `ExplicitSummary` 与 `Translations`；加反射式清单测试遍历全部 init 属性。
  - 验收：分页第 2 页 `.IsTranslated`、`.Translations`、`.Params.summary` 与非分页实例一致。
- [ ] **B1.2 短代码与 hook 重注册**（M）依赖：B0.2
  - 改动：增量路径调用 `RegisterSiteShortcodes`；短代码注册进依赖图；含被改短代码的内容重解析。
  - 验收：watch 下改 `layouts/shortcodes/x.html` 后页面输出变化，无需重启。
- [ ] **B1.3 rename 旧路径清理**（S）依赖：无
  - 改动：`HandleFileChangeAsync` 把 `evt.OldPath` 一并传给 `IncrementalBuildAsync`。
  - 验收：重命名后旧产物删除、树无旧节点、sitemap 无死链。
- [ ] **B1.4 词条页与分页页陈旧清理**（M）依赖：无
  - 改动：增量结束时对比当前 taxonomy 集合与输出目录，删除消失词条页；分页页数缩减时删除多余 `/page/N/`。
  - 验收：删除最后一篇带某 tag 的文章后 `/tags/x/` 消失；分页由 5 页降为 3 页时 `/page/4,5/` 删除。
- [ ] **B1.5 跨文件依赖缓存键修复**（M）依赖：无
  - 改动：`AssetPipeline` 缓存键加入依赖摘要。Sass 用源目录与 includePaths 下全部 `.scss/.sass` 的 `(path,mtime,size)` 聚合哈希，不做 `@import` 文本扫描；JS 用 esbuild metafile 的依赖清单；键含 Flint 版本。
  - 验收：改同目录 `_variables.scss` 后主 CSS 内容变化；改未引用目录的 scss 不触发重编译；缓存键变异测试覆盖两种缩放。
- [ ] **B1.6 static 直通**（M）依赖：无
  - 改动：`CollectAssetFiles` 区分 static 与 assets；static 默认走拷贝路径，不进入 ImageProcessor；新增 `build.optimizeStaticImages`（默认 false），true 时走旧处理；修正 assets/static 覆盖顺序为 static 胜；`--minify` 明确不作用于 static（对齐 Hugo），assets 仍压缩。
  - 验收：默认 static 图片与 CSS 产物与源逐字节一致；开关 true 时与原行为逐字节一致；同名路径 static 覆盖 assets；`--minify` 下 static CSS 保持原样；配置键进入校验与 USAGE。
- [ ] **B1.7 多语言 Section 与 bundle**（M）依赖：无
  - 改动：`Section` 用无语言前缀的 permalink 计算；`KeyForContentFile` 先剥语言后缀再判 index/_index。
  - 验收：`_index.zh-cn.md` 产出 kind=section 的 `/zh-cn/.../` 页；`index.zh-cn.md` 的 bundle 资源可用；`.Section` 为 `posts` 而非 `zh-cn`。
- [ ] **B1.8 配置键大小写归一**（M）依赖：无
  - 改动：解析后一次性构建 OrdinalIgnoreCase 字典，删除逐键双拼写查询。
  - 验收：`BaseURL`、`BuildDrafts`、`base_url` 三种写法均生效；回归用例覆盖 20 个常用键。
- [ ] **B1.9 YAML 类型推断与深合并**（M）依赖：B1.8
  - 改动：`SharedYaml` 递归归一为 `Dictionary<string,object>` 并按 schema 推断 bool/int/float/null；布尔词表兼容 yes/no/on/off。
  - 验收：`buildDrafts: yes` 生效；目录式配置嵌套段逐键覆盖；数值 params 保持数值类型。
- [ ] **B1.10 mass edit 尾事件**（S）依赖：无
  - 改动：dirty 集合加窗口结束定时器补跑；退出风暴模式时立即消费。
  - 验收：风暴窗口最后一次保存后 2 秒内产物更新。
- [ ] **B1.11 CSS 热更新 URL 化**（S）依赖：无
  - 改动：消息改传站点相对 URL；前端按 URL 前缀匹配；绝对路径不再广播。
  - 验收：改 `static/css/main.css` 后页面样式热替换，消息中不含本机绝对路径。
- [ ] **B1.12 菜单 IsActive 与 `:section`**（S）依赖：无
  - 改动：菜单按当前页投影 active（每页一次，避免每页重建整棵菜单）；`ExpandPermalinkTokens` 使用传入 contentDir。
  - 验收：导航高亮正确；`contentDir = "docs"` 时 `:section` 展开为 `docs`。
- [ ] **B1.13 环境变量与 i18n 大小写**（S）依赖：无
  - 改动：单一映射表驱动探测与应用；i18n 候选文件按 FS 语义探测（Windows 忽略大小写，Linux 枚举目录匹配）。
  - 验收：`Flint_BASE_URL` 与 `Flint_BASEURL` 均生效；Linux 上 `zh-cn.yaml` 被正确加载。

### 4.3 B2 资产索引与 static 直通

- [ ] **B2.1 AssetIndex 持久化**（M）依赖：B1.6
  - 改动：新增 `AssetIndexStore`（blob 或 JSON），记录 path、mtime、size、hash、产物路径与哈希。
  - 验收：二次构建 mtime+size 命中率 ≥99%，不读文件内容；产物逐字节一致。
- [ ] **B2.2 资产管线接入索引**（M）依赖：B2.1
  - 改动：`ProcessAssetsAsync` 与增量资产分支先查索引，再决定读文件与处理。
  - 验收：1000 张图片站点二次构建资产段 ≤10% 首次；索引缺失时自动回退全量。
- [ ] **B2.3 图片变换构建级缓存**（M）依赖：B0.3
  - 改动：`TemplateAssetTransforms` 的源字节与摘要按 `path+mtime` 缓存；变换缓存键含 baseUrl 并设上限。
  - 验收：同一图片被 50 页引用只读盘一次；多站点并行构建前缀正确。
- [ ] **B2.4 Fluid 资源变换缓存**（M）依赖：B2.3
  - 改动：`css_sass`、`js_build` 接入构建级缓存，与 Scriban 侧共用实现。
  - 验收：Liquid 站点 100 页引用同一 Sass，dart-sass 进程只启动一次。
- [ ] **B2.5 static 直通产物校验**（S）依赖：B1.6
  - 改动：static 拷贝也走输出索引（mtime+size），未变化免拷贝。
  - 验收：二次构建 static 段接近 0ms。
- [ ] **B2.6 资产矩阵对照**（S）依赖：B2.1-B2.5
  - 改动：图片站、Sass 站、静态资源站三形态产物与源逐字节对比；`bench asset` 回归。
  - 验收：三形态产物一致；`perf gate` 资产项不劣化。
- [ ] **B2.7 资产写盘跳过**（M）依赖：B2.1、B2.2
  - 改动：`WriteOutputAsync` 先查 AssetIndex；源 mtime+size、产物索引、目标文件存在与 mtime/size 四者一致才跳过写入（D43）。
  - 验收：图片站二次构建资产写盘接近 0；外部篡改资产产物后被重写；产物逐字节一致。

### 4.4 B3 写盘跳过默认化

- [ ] **B3.1 写盘跳过默认化**（M）依赖：B0.0、D41
  - 改动：`CachePath` 默认 `.flint-cache/`；`--no-cache` 与 `build.cache=false` 关闭；跳过条件补产物 mtime/size 校验（D42）；`--clean` 绕过写盘跳过但保留索引；`.flint-cache/` 自包含 `.gitignore`；`FileWatcher` 与资产/内容收集排除该目录（D41）；内容 blob 增量写（D40）。
  - 验收：小改构建只有变化页写盘；外部篡改产物后被重写；监视模式下构建不自我触发；`git status` 不显示缓存文件；单文件保存不重写全量内容 blob。
- [ ] **B3.2 写盘索引完整性**（S）依赖：B3.1
  - 改动：`output.blob` 加格式版本号与站点标识；损坏、版本不符、跨站点误用时整站回退全量写盘。
  - 验收：人为破坏 blob 后构建成功且全量写盘；不同站点共用缓存目录不串用。
- [ ] **B3.3 双构建 A/B 报告**（S）依赖：B3.1、B2.7
  - 改动：分"小改构建"与"无变化构建"两口径，万页与 MDN 各计时、产物哈希、内存峰值。
  - 验收：两口径均 ≤1300ms（万页）；产物逐字节一致；报告入库。

### 4.5 B4 渲染管线与站点索引

- [ ] **B4.1 逐页并行渲染**（M）依赖：无
  - 改动：`RenderPagesAsync` 改 `RenderUnit` 队列，去掉 `Chunk(20)`；home 串行段保留。
  - 验收：渲染段 -20% 以上；产物顺序与哈希不变。
- [ ] **B4.2 TemplatePlanIndex**（M）依赖：B4.1
  - 改动：query 五元组到（渲染器、物理路径、闭包）的构建级缓存；路由器一次解析。
  - 验收：每页候选链构建次数从 3 降为 ≤1；候选链单元测试覆盖。
- [ ] **B4.3 PageSiteIndex**（L）依赖：B4.1
  - 改动：构建期建 path→page、kind+name→page、parent/ancestor 链、base 前缀、tag 倒排。
  - 验收：`.GetPage`、`.Parent`、`.Related` 为 O(1) 查表；hugo-book 类主题构建时间下降；产物一致。
- [ ] **B4.4 资源登记并发化**（S）依赖：无
  - 改动：`GeneratedResources` 改 `ConcurrentDictionary` 覆盖写，去掉全局锁与 `RemoveAll`。
  - 验收：并行渲染无锁等待；同 RelPermalink 覆盖语义不变。
- [ ] **B4.5 render hook 上下文复用**（M）依赖：无
  - 改动：stub 全局表构建级单例；Liquid hook 提供同步渲染入口，去掉 `GetAwaiter().GetResult()`。
  - 验收：50 链接文章不再创建 200 个对象；并行渲染无线程池饥饿。
- [ ] **B4.6 partial 缓存失效精确化**（S）依赖：无
  - 改动：模板首次加载不再清空 `_partialResultCache`，改按模板路径定向失效。
  - 验收：首轮并行渲染的 partialCached 命中率提升；改 partial 后仍立即生效。
- [ ] **B4.7 主题矩阵与产物对照**（S）依赖：B4.1-B4.6
  - 改动：21 主题矩阵、三重点主题（hugo-book/fixit/loveit）产物哈希对比。
  - 验收：矩阵对称不回退；渲染段与内存指标入库。

### 4.6 B5 解析与微结构

- [ ] **B5.1 FrontMatter 结构块跳过**（M）依赖：无
  - 改动：快速路径按缩进跳过嵌套结构，不再整段回退 VYaml。
  - 验收：含自定义 params 的站点解析段下降；快速路径与 VYaml 等价性测试扩展。
- [ ] **B5.2 HtmlOutputNormalizer 手写扫描**（S）依赖：无
  - 改动：线性扫描替代两遍正则。
  - 验收：注释页产物一致；每页耗时下降。
- [ ] **B5.3 树 walk 零分配**（M）依赖：无
  - 改动：`RadixTree.WalkDfs` 用路径栈；`NormalizeKey` 静态扩展名表；`DepthOfKey` 不 Split。
  - 验收：万页构建 GC 分配下降；树相关单测全绿。
- [ ] **B5.4 cascade 早退**（S）依赖：无
  - 改动：`MergeAncestorCascades` 在无 cascade 时直接返回。
  - 验收：无 cascade 站点的上下文段耗时下降；有 cascade 站点产物一致。
- [ ] **B5.5 TOC 与 bundle 惰性**（M）依赖：B1.1
  - 改动：`TableOfContents` 与 `Resources` 首次访问时生成并缓存。
  - 验收：不使用 TOC 的站点上下文段下降 30% 以上；模板输出一致。
- [ ] **B5.6 分类 slug 记忆化**（M）依赖：无
  - 改动：term→slug 字典缓存；手写 slug 化替代两条正则；feed 复用已排序集合。
  - 验收：标签密集站点分类段下降 30% 以上；slug 与产物不变。
- [ ] **B5.7 写盘校验与内容 blob 增量**（M）依赖：无
  - 改动：输出路径改相对段校验；`ContentCacheStore` 支持条目级增量写。
  - 验收：万页写盘段 -1%~3%；`--cache` 单文件保存不重写全量 blob。
- [ ] **B5.8 微结构回归**（S）依赖：B5.1-B5.7
  - 改动：解析基准、上下文段计时、分配计数三项对比。
  - 验收：解析段 -20% 以上；上下文段 -30% 以上；无回归。

### 4.7 B6 快照与 serve

- [ ] **B6.1 固定成本快照**（M）依赖：B1 完成
  - 改动：定义配置、data、i18n、模板计划四类快照与 mtime+size 指纹；构建入口按差分选择重载范围。PageContext 保持全量重建（8.1 已论证）。
  - 验收：只改正文时四类快照均不重建；改配置/data/i18n 时对应快照失效且页面更新。
- [ ] **B6.2 serve 配置快照**（S）依赖：B6.1
  - 改动：`PreloadedConfig` 传入每次构建；配置事件驱动重载。
  - 验收：内容保存不再解析配置；改配置 1 秒内生效。
- [ ] **B6.3 data 与 i18n 快照**（M）依赖：B6.1
  - 改动：解析结果按目录 mtime 指纹缓存。
  - 验收：data 100 文件的站点内容保存不再重读 data。
- [ ] **B6.4 增量基准**（S）依赖：B6.1
  - 改动：1000 页复杂主题与万页单文件增量两口径三轮中位。
  - 验收：增量 45~65ms；报告入库。

### 4.8 B7 文档与口径

- [ ] **B7.1 文档三方同步**（S）依赖：全部性能批
  - 改动：README、USAGE、perf-budgets、HOTSPOTS 与实测数字对齐；补测量口径。
  - 验收：grep 旧数字零残留；reality-check 不红。
- [ ] **B7.2 行为变更公告**（S）依赖：B1.6,B3.1
  - 改动：static 直通与输出索引默认化的迁移说明与开关。
  - 验收：CHANGELOG 按模板格式；USAGE 有回退路径。
- [ ] **B7.3 架构文档更新**（S）依赖：B6
  - 改动：新增快照与索引的架构说明；更新 `PAGE-TREE-DESIGN.md` 与性能文档索引。
  - 验收：文档链接可达；架构图与代码一致。

---

## 5 实施顺序与门禁

| 阶段 | 批次 | 出口条件 |
| --- | --- | --- |
| R0 | B0.0、B0.1、B0.2 | 两语料阶段画像入库；deploy 注入修复；config/i18n 不再外发 |
| R1 | B3.1、B3.2、B2.1、B2.2、B2.7、B3.3 | 性能 MVP：小改构建万页 ≤1300ms；图片站资产段 ≤10%；监视模式无反馈循环；产物逐字节一致 |
| R2 | B4.1、B4.2、B5.3、B5.6、B0.3 至 B0.6 | 渲染段 -20%；解析段 -15%；多站点隔离绿；P0 清零 |
| R3 | B1.1 至 B1.13、其余 B4/B5 | 13 项 P1 锁定测试全绿；矩阵对称；渲染与解析目标达成 |
| R4 | B6、B7 | 增量 50~70ms（1000 页）、250~450ms（万页单文件）；serve 事件链修复；文档三方一致 |

第三轮调整的核心是顺序：性能确定性收益（写盘跳过与资产索引）不再等正确性线完成。B3.1 只依赖 B0.0 与 D41，B2 只依赖 B0.0；B1 的失效修复只阻塞被移出本期的渲染跳过，不阻塞写盘跳过。两条线可在同一 checkout 串行推进，互不等待。

固定门禁（每批必跑）：

```
dotnet build Flint.slnx
dotnet test tests/Flint.Core.Tests/Flint.Core.Tests.csproj
dotnet test tests/Flint.IntegrationTests/Flint.IntegrationTests.csproj
dotnet run --project src/Flint.DevTools -- perf gate --runs 3
dotnet run --project src/Flint.DevTools -- theme matrix
```

产物对称与 perf gate 同时绿才允许合并。`perf gate` 红时按环境税归因流程先复测老代码，禁止直接上调基线。

## 6 风险登记

| 风险 | 触发条件 | 缓解 |
| --- | --- | --- |
| 写盘跳过保留坏产物 | 产物被外部改坏或替换后仍存在 | B3.1 跳过前校验产物 mtime/size（D42）；外部修改的后果从"永久坏文件"降为"一次重写" |
| 缓存目录触发 watcher 反馈循环 | 默认开启 `.flint-cache/` 后构建写缓存 | B3.1 同批把缓存目录从 FileWatcher 与资产/内容收集中排除（D41）；验收含"构建不自我触发" |
| 资产索引 mtime 同粒度漏检 | 同一 mtime tick 内等长改写源文件 | 与现有内容缓存同口径的已知边界；`--clean` 或 touch 恢复；不因此放弃索引（收益量级远大于边界概率） |
| static 直通改变用户预期 | 依赖 Flint 自动图片优化或 static CSS 压缩的站点 | 已定默认直通；`build.optimizeStaticImages=true` 恢复图片处理，`--minify` 对 static 的语义在 USAGE 写明（B7.2） |
| Sass 依赖聚合误判 | 聚合范围漏掉 includePaths 外的间接依赖 | 聚合范围取"源目录 + 全部 includePaths"，覆盖面大于实际解析面；宁可多失效 |
| 快照与并行构建冲突 | 同进程多站点共用快照 | 快照按站点实例持有，不进程级共享；多站点隔离测试 |
| 性能收益未达预期 | 依赖假设不成立 | 每批先做 10 分钟探针（单点 A/B），未达阈值即停；B0.0 画像若与旧画像偏差大，B3 目标按比例重算 |

## 7 覆盖声明

一手通读：`SiteBuilder` 五个 partial、`Content` 全链、`Assets` 全链、`Models`、`IO`、`PageTree/RadixTree`、`TaxonomyService/FeedGenerator/SitemapGenerator/PaginationService/MenuBuilder/DataFileLoader/PermalinkEngine`、`DevServer/FileWatcher/LiveReloadNotifier` 关键段、`TemplateLookup/PageTemplateCandidates/FlintMemberAccessStrategy`、Fluid 与 Scriban 渲染入口。

代理覆盖并抽样复核：模板层 37 个文件；`Configuration` 13 个文件；`ModuleManager`、`Server` 5 个文件、CLI 7 个 handler。

未覆盖：`tests/`、`Flint.DevTools`、`Flint.AiGate`、`Flint.ThemeMigrator`、基准工具本身。与产品构建正确性和性能无直接关系。

待复核：D22、D24、D29、D32、D33（代理报告，未逐行验证）。实施前按对应任务补证。

## 8 论证记录与最优路径

三轮红队论证。8.1 记录被证据推翻的假设，8.2 条件边界，8.3 自评，8.4 最优路径，8.5 未进本期候选。

### 8.1 被否决或降级的假设

第一轮（初版方案）：

| 原假设 | 反驳证据 | 结论 |
| --- | --- | --- |
| 输出索引默认开启可让小改构建降 60%~75% | 模板可访问全站页面集合、构建级共享 Store（`ScribanTemplateRenderer.Objects.cs:2229,2276-2281`）、`now()`（`BuiltinTemplateFunctions.cs:566`）。单页输出严格依赖全站输入，内容一改全站签名即变 | 先拆两层；第三轮进一步只保留写盘跳过，渲染跳过移出本期 |
| PageContext 增量重建是增量优化的主要抓手 | 旧画像页面上下文段 1.8%~2.5%（万页 59~130ms）；section 聚合、cascade、派生日期、翻译配对、taxonomy 都依赖全站 | 降级为可选，不进本期 |
| Sass 依赖可用 `@import` 静态扫描获知 | 动态 import、变量路径、includePaths 嵌套使文本扫描不可靠 | 改目录级 `(path,mtime,size)` 聚合哈希 |
| 默认开启缓存无副作用 | FileWatcher 监听整棵源树且只排除输出目录（`DevServer.cs:203`），写 `.flint-cache/` 会触发构建反馈循环 | 新增 D41；B3.1 同批排除缓存目录 |
| 页面对象共享原型重构值得在本期做 | 收益是内存与渲染 CPU；风险是 Scriban 对象语义与 21 主题兼容，改造面 L | 降级为可选增强，不进本期 |
| 54 项任务全部推进才算完整 | 其中若干项收益 <2% 或风险不成比例 | 收缩任务集，按两条线分阶段 |

第二轮（两层化之后）：

| 原假设 | 反驳证据 | 结论 |
| --- | --- | --- |
| 写盘跳过默认化足够安全 | 跳过只校验 `File.Exists` 与索引哈希，不校验产物 mtime/size（`SiteBuilder.Output.cs:512-527`）。产物被外部改坏后仍存在，会永久保留坏文件 | 补 D42：跳过前校验产物 mtime/size |
| 渲染跳过值得本期做 | 无变化构建仍要扫描、解析（内容缓存只省 IO 不省解析）、构建 PageContext、逐页 stat（万页约 400ms）；渲染跳过只再省 300~500ms，却需要全站签名、now/Store/BuildDate 检测与 9 条失效测试 | 移出本期，进 8.5 |
| 资产索引覆盖资产成本 | `WriteOutputAsync` 每次全写资产，索引只优化处理，不优化写盘（D43） | 新增 B2.7 资产写盘跳过 |
| B3.1 依赖 B1 完成 | 写盘跳过不跳过渲染，产物哈希新鲜，与短代码/rename 无关；只依赖 D41 | 依赖改为 B0.0 与 D41，性能线不再被 12 天正确性线阻塞 |
| 小改构建下界 700~1000ms | 解析与渲染仍全付，未变页仍要哈希与 stat，可省的只有写盘系统调用 | 修正为 1000~1300ms |

### 8.2 条件边界

| 条件 | 影响 | 应对 |
| --- | --- | --- |
| B0.0 实测写盘占比 <50% | 写盘跳过的绝对收益下降 | B3 目标按实测比例重算；渲染段与资产段优先级上调 |
| 站点模板大量使用 `now`/Store | 只影响渲染跳过（已移出本期） | 未来重开渲染跳过时按页标记非确定 |
| 站点大量 static 图片且依赖自动优化 | 直通后体积上升 | `build.optimizeStaticImages=true`；迁移公告给出体积对比 |
| 主题使用动态 Sass import | 目录聚合可能过度失效 | 只损失缓存命中率，不产出陈旧产物 |
| 同进程多站点构建 | 快照与索引可能串用 | 按站点实例持有，键含站点标识；隔离测试 |
| 源文件在同一 mtime tick 内等长改写 | AssetIndex 与内容缓存漏检 | 已知边界，与现有 `--cache` 同口径；`--clean` 或 touch 恢复 |

### 8.3 自我评分

| 维度 | 评分 | 依据 |
| --- | --- | --- |
| 正确性覆盖 | 8/10 | P0 三项、P1 主项全覆盖；D22/D24/D29/D32/D33 仍 [待复核] |
| 性能收益置信度 | 8/10 | 口径收缩到写盘跳过与资产索引，两者与 site 依赖无关；首次构建与渲染段收益仍依赖 B0.0 |
| 实施风险 | 7/10 | 渲染跳过移出，剩余风险集中在快照与 static 语义 |
| 可验证性 | 9/10 | 每项有机械验收；产物逐字节与矩阵对称是硬门禁 |

未达 9 分的原因：收益数字仍是 [推断]，必须等 B0.0 与批次 A/B 实测；5 条代理断言待复核。

### 8.4 最优路径

| 波次 | 内容 | 规模 | 产出 |
| --- | --- | --- | --- |
| 第一波 | R0（B0.0、B0.1、B0.2）+ R1（B3.1、B3.2、B2.1、B2.2、B2.7、B3.3） | 7~9 天 | 小改构建 -50%，资产段接近 0，P0 安全项清零 |
| 第二波 | R2（B4.1、B4.2、B5.3、B5.6、B0.3 至 B0.6） | 5~6 天 | 渲染段 -20%，解析段 -15%，多站点隔离 |
| 第三波 | R3（B1 全量、其余 B4/B5）+ R4（B6、B7） | 11~14 天 | P1 清零，增量 50~70ms，文档收口 |

判断点：第一波结束若小改构建未达 ≤1300ms，先查画像与写盘段，不在未验证的收益上叠加第二波。两条线改动面不同，可在同一 checkout 串行推进，避免并行写 bin/obj。

### 8.5 未进本期的候选

| 候选 | 理由 | 重开条件 |
| --- | --- | --- |
| 渲染跳过（全站签名） | 边际收益 300~500ms，陈旧风险与签名工程不成比例 | 无变化构建成为主场景，且有精确依赖追踪手段 |
| 持久化解析结果缓存 | 反序列化成本接近解析成本（`ContentCacheStore` 的设计结论） | Markdown AST 序列化方案成熟，或解析段占比 >15% |
| PageContext 增量重建 | 收益 <2%，语义等价成本高 | 页面上下文段实测 >10% 总时间 |
| 页面对象共享原型 | L 级风险，主题兼容面大 | 渲染内存或 CPU 成为主瓶颈，且有独立验收窗口 |
| 全局上下文自动转义 | 引擎能力不支持，破坏主题兼容 | 上游引擎提供上下文转义能力 |
| 模板 `now`/Store 精确依赖追踪 | 需渲染期字节码级插桩 | 渲染跳过需要覆盖小改构建 |

## 附录 A 验收命令

| 用途 | 命令 |
| --- | --- |
| 编译 | `dotnet build Flint.slnx` |
| 单元测试 | `dotnet test tests/Flint.Core.Tests/Flint.Core.Tests.csproj` |
| 集成测试 | `dotnet test tests/Flint.IntegrationTests/Flint.IntegrationTests.csproj` |
| 性能门禁 | `dotnet run --project src/Flint.DevTools -- perf gate --runs 3` |
| 性能报告 | `dotnet run --project src/Flint.DevTools -- perf run` |
| 主题矩阵 | `dotnet run --project src/Flint.DevTools -- theme matrix` |
| SSG 基准 | `dotnet run --project src/Flint.DevTools -- bench ssg` |
| 阶段计时 | `FLINT_TRACE_PHASES=1 <构建命令>` |

## 附录 B 缺陷证据锚点

| 缺陷 | 关键证据 |
| --- | --- |
| D01 | `DeployHandler.cs:414-424` 使用 `Arguments` 字符串；`:132` 与 `:201` 插值 remoteUrl |
| D02 | `SiteBuilder.Incremental.cs:461-505` 的 identity 判定不含 config 目录与 i18n；`:370-400` 把非 md 非模板文件当资产 |
| D04 | `ITemplateRenderer.cs:693-741` 的 Clone 字段列表无 `ExplicitSummary` 与 `Translations` |
| D05 | `SiteBuilder.cs:164` 全量路径注册短代码；`SiteBuilder.Incremental.cs` 无对应调用 |
| D08 | `AssetPipeline.cs:106` 键 = 选项指纹 + 类型 + 入口内容哈希 |
| D09 | `SiteBuilder.Output.cs:88-89` 先 assets 后 static，`TryAdd` 先到先得 |
| D25 | `ScribanTemplateRenderer.Objects.cs:506-528` 的 `chain.AddRange(allPages.Where(...))` |
| D26 | `ScribanTemplateRenderer.Objects.cs:1626-1637` 每次调用 `Search` 线性扫描 |
| D28 | `FluidResourceFilters.cs:404` 直接调 `TemplateAssetTransforms.CompileSass` |
| D34 | `SiteBuilder.Render.cs:477-490` 的 `Chunk(20)` 与批内 `foreach` |
| D35 | `SiteBuilder.Tree.cs:710` 第二次全排序；`:1367` 每页 TOC 渲染；`RadixTree.cs:281` 键拼接 |
| D41 | `DevServer.cs:203` 只排除输出目录；`FileWatcher.cs:58-66` 监听整棵源树 |
| D42 | `SiteBuilder.Output.cs:512-527` 跳过条件含 `File.Exists`，无产物 mtime/size 校验 |
| D43 | `SiteBuilder.Output.cs:569-586` 资产写盘无跳过，每次全量写 |

---

本文件是施工图而非结论快照，已经过三轮红队论证（第 8 章记录了被推翻的假设与条件边界）。每批完成后更新任务勾选、实测数字与风险登记；未实测的收益数字在合入前保持 [推断] 标注。B0.0 的画像重测是所有性能目标的前置，实测与旧画像偏差超过 30% 时先重排批次。
