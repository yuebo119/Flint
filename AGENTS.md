# Flint 项目规范

> 只保留自动化检查覆盖不到的判断规则。可机械验证的规则在 `src/Flint.AiGate`、分析器、测试与 CI 中，本文件不复述。

## 提交前

```bash
dotnet build Flint.slnx -c Release
dotnet run --project tests/Flint.Core.Tests -c Release
dotnet run --project src/Flint.AiGate -c Release -- gate-check
```

引擎改动追加 AOT 发布：`dotnet publish src/Flint.Cli -c Release -r win-x64 --self-contained -p:PublishAot=true`。

## 判断规则

- 性能结论必须来自同机交错 A/B 实测，阈值唯一真源是 `scripts/perf-baseline.json`；被否决的优化与重开条件在 `.ai/perf-ledger.md`（工作区外），重开需新证据。
- Hugo 兼容争议以 `tools/hugo-bin/hugo.exe` 的实测为准；已知差异登记在 `docs/HUGO-COMPAT-MATRIX.md`，不接受静默差异。
- 公共行为变更同批更新 `docs/USAGE.md` 或 `docs/API.md`；`docs/api-reference.md` 由 `scripts/api-extract.cs` 生成，不手改。
- `main` 只经 PR 从 `dev` 合并；已发布 tag 不移动；push/publish/release 等外发动作需用户对该动作本身显式授权。
- 新脚本按任务选语言：hook 或反复运行用 `.mjs`，非平凡类型逻辑用 C# 文件型应用，单次管道用 shell。

## 文档入口

- 工程规范：`docs/CONVENTIONS.md`
- 模板作者：`docs/TEMPLATE-STANDARD.md`
- 当前状态与未决项：`.ai/state.md`（工作区外，由会话启动注入摘要）
