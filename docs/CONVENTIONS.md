# Flint 工程规范

> 本文只记录编译器、门禁、测试无法表达的判断与取舍。可机械验证的规则以载体为准：
> `Directory.Build.props`、`.editorconfig`、`src/Flint.AiGate`（FLINT-G1..G20）、`tests/`、`.github/workflows/`、`scripts/perf-baseline.json`。
> 载体与本文冲突时信载体；同一次提交内修正本文。

## 1. 结构与依赖

- `Flint.Core` 零项目引用；`Flint.Cli`、`Flint.ThemeMigrator`、`Flint.DevTools` 引用 Core。FLINT-G1/G2 守 Core 不反向引用。
- `src/*/` 按功能域分文件，不建 `Helpers/`、`Utils/` 模糊目录。单文件超约 1500 行按职责拆 `<Type>.<Aspect>.cs`，文件名必须是主类型加点号方面。
- 新 `.cs` 文件先定位领域目录；找不到匹配目录说明设计需要重审。

## 2. 编译与 AOT

- `Directory.Build.props` 是单目标、语言版本、可空、零警告、分析器级别的唯一来源；不在 csproj 覆盖。
- Release 走 Native AOT + `OptimizationPreference=Speed`。不开 `InvariantGlobalization`：该模式移除 tzdata，`Asia/Shanghai` 这类 IANA 名会直接中止构建；跨机器确定性由启动期 `InvariantCulture` 保证。
- **引擎改动的验收终点是 AOT 发布成功且产物可用**。调试态通过不等于交付态通过。
- 热路径不新增反射：模板函数显式注册，类型分派用泛型或字典，禁 `MakeGenericType`、`Activator.CreateInstance`、运行时代码生成。FLINT-G7 守已知模式；Scriban 自身的反射与 Hugo `reflect` 命名空间是已评估例外。

## 3. 代码约定

- 对外 API 用 `Task`/`ValueTask`，热路径优先 `ValueTask`；禁 `async void`（FLINT-G5）；取消令牌透传到 IO 边界，不静默丢弃（CA2016 为 error）。
- 库代码 await 默认 `ConfigureAwait(false)`。存量未全量补，CA2007 当前未启用；新增代码遵循，存量治理是独立任务。
- 公共入口用 `ArgumentNullException.ThrowIfNull`；模板对象模型一律 nil 安全，主题作者会写 `$x?.y?.z`，中间节点为 nil 时返回 nil 而不是抛异常。
- 异常不用于控制流，预期情况用 `Try*` 或返回值。模板渲染失败按单页记入 `errors` 继续构建；配置、目录等结构级错误中止。catch 需要 `when` 过滤，吞异常必须注释理由（FLINT-G18 棘轮）。
- 性能优先类型：只读入参 `IReadOnlyList<T>`，大文本 `StringBuilder`，字节缓冲 `Span<byte>`/`stackalloc`，高频查找 `Dictionary` 加初始容量。审查口径是“这个成员访问会不会每页重算”。

## 4. 注释

- 注释全中文，标识符英文。注释写为什么，不写做什么。
- 非显然决策带依据：Hugo 版本号、探针命令、受影响主题、实测数字。三种形态：结论式注释、实测锚点、历史否决记录。
- 公共 API 应有 `<summary>`；当前未启用 CS1591 强制，新增公共成员按此写。复杂决策用 `<para>` 分节，与行内注释二选一。

## 5. 命名

- 类型名等于文件名；接口 `I*`；模板函数类 `*Functions`；测试类 `*Tests`。
- 测试方法用中文描述性名称、下划线连接。1120 个测试的失败输出就是缺陷清单，中文名可直接裁剪进提交信息。
- 模板侧成员 snake_case；Hugo 兼容层在注释保留 Hugo 拼写。

## 6. 工程

- CPM：版本只在 `Directory.Packages.props`，csproj 不写 `<Version>`（FLINT-G4）。新增依赖先答 BCL 能否做到。
- `scripts/` 现有两类：`engine-ab.sh` 供 CI 性能对照；`api-extract.cs`、`probes/*.cs` 是文件型应用。新脚本按任务选语言：hook 或反复运行 `.mjs`，非平凡类型逻辑 C# 文件型应用，单次管道 shell。
- 外部工具在 `global.json` 或 props 固定版本；Hugo 参照真源是 `tools/hugo-bin/hugo.exe`。

## 7. 测试

- xUnit v3 + Microsoft.Testing.Platform；单项目运行 `dotnet run --project tests/<项目> -c Release`；过滤器 `-filter "/<程序集>/<类>/*"`，Git Bash 下 `MSYS_NO_PATHCONV=1`。
- 分层：`Flint.Core.Tests` 单元与 Hugo 语义；`Flint.IntegrationTests` 站点端到端；`Flint.ThemeMigrator.Tests` 迁移器；`Flint.PerformanceTests` 本地基准。测试数量以运行输出为准，文档不写易漂移的总数。
- 先复现后修复：bug 先写失败测试，红到绿才算修好。断言写期望值，不写非空/非 null。外部真源对照的语义测试在注释写明 Hugo 版本与命令。环境依赖测试标 Skip 原因，不许静默跳过。

## 8. Hugo 兼容

- 兼容争议以 `tools/hugo-bin/hugo.exe` 实测为准；除非有 Flint 侧架构理由（如 AOT 约束），行为向 Hugo 对齐，理由写进注释与 `docs/HUGO-COMPAT-MATRIX.md`。
- 兼容改动的验证三层：构建 0 警告 + AOT 发布；与 Hugo 对同一站点/模板产出对比，差异可解释；需要浏览器行为的改动用 Playwright 验证控制台与关键 DOM。只过构建层等于未验证。
- 不得为让测试通过而改测试期望；先判断是 Flint 错还是测试过时。已知差异登记在 `docs/FLINT-VS-HUGO.md` 与矩阵，不接受静默差异。
- 主题矩阵 21 个主题是回归编队。模板函数或渲染链改动至少跑 blast radius 内主题；声称全矩阵通过必须附通过数。
- 双引擎路由唯一入口 `TemplateEngineRouter`：`.liquid` 走 Fluid，Hugo `.html` 走 Scriban，显式 `engine` 覆盖。Fluid 热路径不新增对 Scriban `Template`/`ScriptObject` 的直接依赖；共享文本与变换核心走 `TemplateAssetTransforms`、`TemplateTextFunctions`。`EngineIsolationTests` 守程序集引用，`BuiltinTemplateFunctions` 静态调用是既有例外。
- 模板可见模型类型必须登记 `[FluidRegister]`。未登记类型在封闭访问策略下返回 null，不是反射回退；构建只产生 FLUID001 告警。`FluidRegisterConsistencyTests` 守清单一致。

## 9. 文档

- 文档职责见下表。新增文档必须登记；FLINT-G19 检查 `docs/*.md` 与登记表双向一致。
- `docs/api-reference.md` 由 `scripts/api-extract.cs` 从 `src/Flint.Core` 生成，不手改。public API 变更后运行：
  `dotnet run --file scripts/api-extract.cs -- src/Flint.Core --out docs/api-reference.md --index tmp/type-index.md`
  并把 `tmp/type-index.md` 替换进 `docs/API.md` 附录 A。
- `docs/API.md` 的适用版本必须等于 `Directory.Build.props` 的 `<Version>`；FLINT-G20 守此一致性。
- 行为变更同批更新 `docs/USAGE.md` 或 `docs/API.md`；Hugo 差异同批更新矩阵状态。修不了的已知问题写进对应文档的已知事项，禁止口头流传。

| 文档 | 职责 |
| --- | --- |
| `README.md` / `README.en.md` | 项目门面：定位、特性、快速开始 |
| `docs/USAGE.md` | 用户使用手册（CLI、配置、内容、部署） |
| `docs/API.md` | 引擎 API 指南：对象模型、装配步骤、扩展点、稳定性 |
| `docs/api-reference.md` | 完整成员清单，脚本生成 |
| `docs/CONVENTIONS.md`（本文） | 工程判断规则 |
| `docs/TEMPLATE-STANDARD.md` | 模板制作规范（Fluid） |
| `docs/LIQUID-GUIDE.md` | Liquid 技术指南 |
| `docs/HUGO-COMPAT-MATRIX.md` | Hugo 兼容差异清单与回归位置 |
| `docs/FLINT-VS-HUGO.md` | 已知差异登记册 |
| `docs/HUGO-GAP-TASKS.md` | 差距任务清单（已关闭，历史） |
| `docs/THEME-COMPAT-PLAN.md` | 主题适配进度 |
| `docs/C-SHARP-MIGRATION-PLAN.md` | 非 C# 代码 C# 化整改（已完成） |
| `docs/FLUID-MIGRATION-PLAN.md` | Fluid 主力化迁移（已实施） |
| `docs/PERFORMANCE-OPTIMIZATION.md` | 性能优化历史记录 |
| `docs/PERFORMANCE-PLAN.md` | R6 性能计划（历史） |
| `docs/PERFORMANCE-TASKS-R7.md` | R7 任务清单（历史） |
| `docs/OPTIMIZATION-PLAN-2026-12-09.md` | 52 项优化施工图（历史） |
| `docs/OPTIMIZATION-IMPLEMENTATION-2026-12-10.md` | 52 项实施记录（历史） |
| `docs/PAGE-TREE-DESIGN.md` | 页面树设计（已实施） |
| `docs/LAZYPAGEOBJECT-DELEGATION-DESIGN.md` | 页面对象委托设计（已实施） |
| `docs/IMGCS-REQUIREMENTS.md` | ImgCs 需求跟踪 |
| `docs/NET11-UPGRADE-ASSESSMENT.md` | .NET 11 升级评估（历史） |
| `docs/AI-QUALITY-AUDIT.md` | AI 产出质量审计（历史） |
| `docs/review/epsl-carpet-2026-10-11.md` | 地毯审计记录（历史） |
| `theme-migrator/THEME-MIGRATOR-PLAN.md` | 迁移器施工日志（历史） |
| `demo-sites/README.md` | 演示站与主题矩阵工作流 |

## 10. Git

- 提交格式 `类型：中文描述`。类型取 `新功能`、`修复`、`优化`、`重构`、`文档`、`测试`、`构建`、`CI`、`发布`、`基准`、`环境`。
- 正文写修了什么、之前会怎样；超过 3 个文件列根因清单。一个 commit 对应一个可独立回滚的变更。
- `main` 只经 PR 从 `dev` 合并，不接受日常直推；`dev` 是集成分支，feature 从 `dev` 创建、合并后删除。单人高频小步可直接提交 `dev`；会有协作者 review 的改动必须走 feature + PR。
- 已发布 tag 不移动、不重打；删除 release/tag 需用户明确指示。`dev → main` 合并与 push/publish/release 都属外发动作，需用户对该动作本身显式授权。

## 11. 演示站

- `demo-sites/<主题>/` 是案例站生成物，源头在 `fixtures/`；`gallery-source/` 与 `gallery/static/shots` 入库，`public/` 不入库。
- 每主题独立端口，画廊 8400，主题从 8401 起。服务是单进程 `demo-serve`（TcpListener）；经 `dotnet run` 启动会多挂宿主父进程，脚本改为 build 后直启。
- Windows 下重建前必须先停服务，解释器 CWD 会锁 `public/`。

## 12. 提交前

按改动范围选跑，引擎改动全跑：build、Core.Tests、AOT 发布、Hugo 三层验证（兼容改动）、blast radius 主题矩阵、文档同步、`git status` 只暂存相关文件。具体命令见 `AGENTS.md`。

## 13. 机械载体

| 规则 | 载体 |
| --- | --- |
| 零警告、分析器级别、单 TFM、CPM | `Directory.Build.props`、`Directory.Packages.props`、FLINT-G3/G4 |
| Core 依赖方向、接口命名、反射、占位符、异常纪律 | FLINT-G1/G2/G5/G6/G7/G8/G9/G10/G11/G12/G18 |
| Console、时间注入、sync-over-async 棘轮 | FLINT-G13/G14/G17 |
| 文档登记、API 版本一致 | FLINT-G19/G20 |
| Fluid/Scriban 隔离、FluidRegister 清单 | `EngineIsolationTests`、`FluidRegisterConsistencyTests` |
| 性能阈值 | `scripts/perf-baseline.json` + DevTools `perf` 门禁 |
