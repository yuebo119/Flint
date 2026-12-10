# 优化方案实施记录（2026-12-10）

> 对应施工图：`docs/OPTIMIZATION-PLAN-2026-12-09.md`（52 项任务）。
> 本文件记录**已实施部分的架构变化**与**与方案的偏差**，作为 B7.3 的架构说明。
> 未实施项与原因见文末。

## 1. 索引层落地状态

| 索引 | 方案设计 | 实际实现 |
| --- | --- | --- |
| TemplatePlanIndex | query 五元组 → 渲染器/路径/闭包 | **未实施**。B4.1 逐页并行后候选链构建仍是每页 3 次，收益需与主题矩阵一起验收 |
| PageSiteIndex | 构建期 path/kind/parent/tag 倒排 | **未实施**（O(N²) 的 `.Parent`/`.GetPage` 仍在渲染期线性扫描） |
| AssetIndex | 源路径 → mtime/size/hash + 产物信息 | **已实施**：`Assets/AssetIndexStore.cs`，FLASSET1 格式、站点标识、原子写；源与产物 mtime+size 四者一致时零 IO（读文件、处理、写盘全跳过） |
| OutputWriteIndex | RelPermalink → 产物哈希 + mtime/size | **已实施**：`output.blob` 格式 FLOTP2，payload = 站点标识(8)+哈希(8)+mtime(8)+size(4)；跳过前校验产物未被外部修改（D42） |

## 2. 写盘跳过与缓存默认化（B3）

- 持久缓存默认开启：CLI `--no-cache`、站点配置 `[build] cache = false` 关闭；
  `--cache` 保留为兼容开关（语义等同默认）。
- `.flint-cache/` 自包含 `.gitignore`（内容 `*`），不污染站点根。
- 监视器（`serve`）与增量入口排除缓存目录（D41）：构建写缓存不触发自身。
- `--clean` 绕过写盘跳过（产物已删）但仍回写索引；索引损坏/站点标识不符时整站回退全量写盘。
- 内容 blob（`content.blob`）维持"未变条目不重写"的既有行为；**条目级增量写（D40）未实施**——
  需要分片或追加式格式重构，watch 下每次全量重建仍付一次 blob 全量写（万页 ~7.7MB）。

## 3. static 直通（B1.6）

- `static/` 默认原样拷贝：不解码重编码、不压缩、不生成指纹名；`assets/` 仍走处理管线。
- `[build] optimizeStaticImages = true` 恢复旧行为（static 图片走图片处理）。
- 覆盖顺序修正：同输出路径 `static/` 胜 `assets/`（D09，此前实现与注释相反）。
- `--minify` 不作用于 static（对齐 Hugo）。

## 4. 增量失效（B1.2 / B1.4 / B1.5 / B0.2）

- 全局 identity 扩充：`config/`、`i18n/`、`layouts/shortcodes/**`、`layouts/_shortcodes/**`、
  主题同名目录。这些变更转全量并**不再**作为资源写入输出根（D02）。
- 词条页清理：增量与全量路径按当前 taxonomy 全集刷新输出集合，删除消失词条页与
  缩减后的多余 `/page/N/`（D07）。分页页集合按"上轮是否曾分页 + 当前数据页数"推导。
- 重命名：`Renamed` 事件把 OldPath 交给增量，旧树节点与旧产物被清理（D06）。
- Sass 缓存键含依赖聚合（入口源目录 + 全部 IncludePaths 下 `.scss/.sass` 的
  path/mtime/size，FNV-64，键含 Flint 版本）；JS 侧 esbuild metafile 依赖清单未做。
- 分页登记键统一为 `Paginator.BaseRelPermalink`（列表根）：第 N 页带 `/page/N/`
  后缀的路径与产出端查询 key 不一致是调查中发现的既有缺陷，已修。

## 5. 渲染与上下文（B4.1 / B5.x）

- 渲染：`Chunk(20)` 批内串行改为逐页并行（主段与补页段），home 串行段保留。
- `GeneratedResources` 改 `ConcurrentDictionary` 覆盖写（去全局锁与 O(n) 去重）。
- `partialCached` 结果缓存只在**模板重载**时失效；首载新模板不再清空。
- `TableOfContents` 与 `Resources` 惰性化（首次访问才渲染/枚举，分页克隆拷贝工厂）。
- cascade 合并无 cascade 时早退；`GenerateSlug` 记忆化 + 手写扫描；
  `NormalizeKey` 静态扩展名表、`DepthOfKey` 零分配段计数。
- `HtmlOutputNormalizer` 两遍正则改单遍手写扫描（script/style 整体保留、条件注释只剥标记），
  测试内保留正则参考实现对拍。
- 输出路径护栏改段校验（rootsed/".." 段），省每页一次 `GetFullPath`。

## 6. 安全（B0 系列）

- deploy 子进程参数一律 `ArgumentList` 单参传递；remote URL 白名单（拒 `-` 前缀、
  空白/控制字符、非白名单协议）；S3 桶名规则校验。
- 渲染器静态槽位实例化：`AttachImageOps` 随 `BuiltinTemplateFunctions` 实例、
  `FluidHugoFilters` 过滤器表随渲染器实例；`ImageTransformCache` 键含资源名与 baseUrl、加上限。
- lockfile 写入前剥离 http/https userinfo；git 模块安装 staging→backup→换入原子化；
  `.git` 元数据判定改精确段比较。
- HTML 属性位恒常编码（img 的 src/srcset/sizes/alt、代码块 lang）；`safe*` 返回
  `SafeString`；`security.autoEscapeTemplates` 严格开关**已实现执行层**（默认关，
  见偏差表 B0.4 行）。

## 7. serve 配置快照（B6.2）

DevServer 首次构建建立配置快照，内容保存事件复用；配置类事件（顶层
`flint./config./hugo.` 或 `config/` 目录）触发重载。data 与 i18n 快照（B6.3）未做。

## 8. 与方案的偏差（逐项）

| 项 | 方案 | 实际 | 原因 |
| --- | --- | --- | --- |
| B0.4 严格转义 | 开关开启时全局实体转义 | **已做（严格模式子集）**：`security.autoEscapeTemplates=true` 时 Title/Description/Params/菜单名在模型取值时实体化，`.Content`/`summary`/`inner` 与 SafeString 原样；开关存构建作用域实例（并行构建隔离）；Fluid 访问器按精确名注册 Pascal+小写双键（Fluid 3 注册表 Ordinal 查找） | 引擎无输出拦截点，采用"文本字段模型层转义"替代全局拦截；正文二次编码风险由默认关闭规避 |
| B1.12 菜单 IsActive | 每页投影 active | **已做**：`BuildRenderStateAccess` 独立 AsyncLocal 当前页；Fluid 侧 `ActiveMenuItems`（IReadOnlyList 按页重算+缓存）、Scriban 侧 `MenuCollectionProjection`（重写 `ScriptObject.TryGetValue`，按「页+菜单」缓存上限 256）；规则收口 `MenuBuilder.ComputeIsActive`（修 `/posts` 误匹配 `/posts-other`） | 未按"站点对象按页重建"实现：站点对象保持共享，只投影菜单值 |
| B4.2 模板计划索引 | query 五元组缓存 | **已做**：两渲染器 ResolvePageTemplatePath 值语义缓存（含负缓存），每页候选链 2~3 次降为 1 次 | — |
| B4.3 站点索引 | path/kind/parent/tag 倒排 | **已做**（Scriban 侧）：PageLookupIndex 一次 O(N) 构建，ContainerChain 与 GetPage 查表；未命中回退线性（子路径语义保持） | Fluid 侧无 GetPage/Parent 投影，无需索引 |
| B4.5 hook 上下文复用 | stub 单例 + Liquid 同步入口 | **部分**：stub PageContext/SiteContext 已提静态单例；同步入口不可行（Fluid 3.x 无同步渲染 API，反编译确认） | — |
| B5.2 | 手写线性扫描 | 已做 | — |
| B5.7 内容 blob 增量 | 条目级写 | **已做**：格式 v2 追加式记录流，单文件改动只追加；超活跃 2 倍自动压缩；条目集缩小强制全量重写 | — |
| B6.1/B6.3 | 四类快照 | **已做**（配置/data/i18n 三类）：目录指纹缓存，serve 内容保存不再重读解析 | 模板计划快照由 B4.2 的路径缓存承担 |
| B1.7/B1.9 | 多语言 bundle、YAML 类型推断 | 已做（bundle/语言后缀、深合并/布尔词表） | — |
| B7.1 | README/perf-budgets 数字对齐 | **部分**：README 缓存/static 语义与实测数字已同步；首屏 11 臂矩阵未重跑（用户既有裁决：不自动触发全量矩阵） | — |

## 9. 验证基线

- Core 1687 项（Skipped 2 为环境项）；集成全量 1673 项（分批全绿：BuildPipeline 141 /
  Templates 225 / Cli 184 / Content 300 / Configuration 178 / DevServer 82 /
  ErrorHandling 84 / ErrorInjection 26 / Assets 68 / Generators 66 / Modules 47 /
  Performance 47 / Smoke 6 / TestData 57 / Utilities 113 / Fixtures 49）。
- 万页 AOT：冷构建 2681ms / 无变化 473ms / 小改 515ms；产物与 `--no-cache` 构建 diff 0。
- perf gate 9/9 PASS（2026-12-10 安静窗口复跑：小型 100 页 33.7ms +9.4%、
  万页 1792.8ms +4.3%、增量 48.0ms +1.2%，阈值 20%）。
- S3 反向验证：B1.2 短代码、B1.4 词条清理、B1.5 依赖键、B1.9 深合并均经"禁用红/启用绿"闭环。
- B1.12/B0.4 主题矩阵：9 主题产物 diff 0（ananke/hugo-book/papermod/hugo-coder/
  blowfish/loveit/stack/techdoc/fixit）；relearn 的目录布局差异经 dc881f8 旧代码
  对照确认为基准陈旧，非本轮引入。
- B1.12 语义边界：`is_active` 是 Flint 扩展（URL 前缀），`has_menu_current`/
  `is_menu_current` 保持 Hugo 的 `MenuEntry.Page` 语义——config 菜单项无页面
  对象恒 false，front matter 菜单项按页面判定（MenuItem.HasPage 标记）。
