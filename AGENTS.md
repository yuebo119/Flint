# Flint

- 构建：`dotnet build Flint.slnx -c Release`
- 测试：`dotnet run --project tests/Flint.Core.Tests -c Release`
- 门禁：`dotnet run --project src/Flint.AiGate -c Release -- gate-check`
- 引擎改动追加 AOT 发布。
- 只改与本任务相关的文件，不弱化现有测试。
