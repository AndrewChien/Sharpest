# .NET 运行时统一到 10.0.10

按用户要求，当前项目中显式要求的 .NET 10.0.14 统一改为本机安装的 10.0.10。SDK 仍由 `global.json` 固定为 10.0.302，目标框架仍为 `net10.0`。

调整范围：整数 NativeAOT EXE、稳态 NativeAOT DLL、稳态宿主、保留对象宿主和重分配宿主共五个项目的 `RuntimeFrameworkVersion`，以及 `eng/toolchain.json` 的 NativeAOT 版本声明。两个 NativeAOT 项目的锁文件经 NuGet 重新求值生成，ILCompiler、对应 win-x64 编译器包及 ILLink.Tasks 均解析为 10.0.10；没有手工替换包内容哈希。

首次还原时，两个 NativeAOT 项目因 NU1903 被仓库的“警告视为错误”策略阻止。NuGet 报告的公告为 `GHSA-p3jp-9v83-76w9`，受影响组件涉及 Brotli 解码。为保留用户指定的本机版本，这两个基准工程将 NU1903 加入 `WarningsNotAsErrors`：审计继续启用，警告在还原和发布日志中继续显示，其余警告策略保持原样。这不意味着该版本已修复公告中的问题。

验证结果：五个工程均通过重新还原、`--locked-mode` 还原及 Release 构建或发布；其中两个 NativeAOT 工程带上述可见审计警告成功发布 EXE / DLL。三个宿主产物的 `includedFrameworks` 均为 Microsoft.NETCore.App 10.0.10，稳态宿主实际运行报告 `RuntimeVersion=10.0.10`。

- 整数 NativeAOT EXE 退出值为 59776，与原任务期望一致。
- 新保留对象宿主调用解析适配器，结果为 7，观察到一次 17 B 分配和对应释放。
- 新重分配宿主调用已冻结的 grow 导出，count=257、seed=7，结果为独立公式得到的 16519，结束后无残留块。
- 新稳态宿主加载本轮发布的 NativeAOT DLL 与 Sharpest / Rust DLL，内置边界校验通过，八条 smoke 输出通过。该运行与完整回归并发，不用于耗时比较。

本轮只验证版本配置、锁定依赖、发布和执行路径，不产生新的运行性能结论。旧基准报告和 `benchmarks/results` 冻结档案中的 10.0.14 是当时的测量环境记录，保留原始字节；基准入口文档已明确当前复现采用 10.0.10。

本机原始还原、构建、发布、运行日志及 JSON 位于 `artifacts/dotnet-runtime-validation/`。后续 UTF-8 整数解析档案将重新收集调整后的宿主源码和产物，不沿用临时命令行版本覆盖。
