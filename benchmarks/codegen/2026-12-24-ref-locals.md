# ref 局部：直接对齐 Rust 的代码生成

日期：2026-12-24。主参照始终为 Rust；本批检查局部借用的代码生成和输出，没有新增运行时间或进程内存结论。

## 配置与可复核证据

运行 `pwsh -NoProfile -File eng/ref-local-codegen.ps1 -OutputDirectory benchmarks/results/2026-12-24-ref-locals-final-win-x64`，再运行 `py eng/verify-ref-local-codegen.py benchmarks/results/2026-12-24-ref-locals-final-win-x64 --save`。证据目录已经存在时脚本拒绝覆盖，复核已有批次省略 --save，重建请使用新目录。

结果目录同时保留源码和原生产物副本。`summary.json` 记录 50 项 SHA-256、工具链、固定 Windows x64/x86-64 与 O2 配置；`codegen-verification.json` 独立检查全部指纹、210 个输出、PE 导出和双方优化 IR。Rust 为 1.98.1 / LLVM 22.1.8，edition 2024、panic=abort、无 LTO/PGO；Sharpest 为 LLVM 20.1.2、default<O2> 及目标机器 Default（2）。双方 LLVM 版本和前端管线不同，不预设最终调度、展开或寄存器分配完全相同。

初批 `2026-12-24-ref-locals-win-x64` 与随后最终批次分别保存。初次完整回归为 2,094 项和十一个原生示例通过；补上 ref var 多变量声明的拒绝规则及只读借用诊断后重新编译，双方各自 .text 的 SHA-256 与初批相同。最终源码完整回归为 2,095 项及十一个示例通过，日志、TRX、受测源码与文档快照保存在最终批次 verification/。这两批没有计时。

`native/codegen/*.disasm.txt` 来自同次编译实际 DLL 的 dumpbin 结果，PE 文件指纹也与保存的 DLL 核对。Rust `.ll`/`.s` 与 DLL 由同一次 rustc 调用生成，Sharpest 同时保留输入 `.ll` 与优化后 `.codegen.ll`。

## 结果与差距

| 内核 | 场景 | Sharpest 热点范围 / 字节 | Rust 热点范围 / 字节 |
| --- | --- | --- | --- |
| scalar | 整数 ref、每轮重借用、最终只读借用 | RVA 1000–1064 / 100 B | RVA 1200–1268 / 104 B |
| fields | Copy struct、两个不相交可写字段 | RVA 1070–11AF / 319 B | RVA 1000–112F / 303 B |
| owned | Holder→内嵌 Owner→Node、字段重借用 | RVA 11B0–125F / 175 B | RVA 1130–11F2 / 194 B |

范围为半开区间，不含函数之间的对齐。Rust fields/owned 边界可由 PE `.pdata` 交叉核对；叶函数及 Sharpest 范围以导出入口、实际指令和最后 ret 确认。字节数描述当前函数代码，并非运行时间、完整部署闭包或应用内存。

三个内核的双方优化 IR 都没有 alloca、load 或 store，也没有实际分配/释放。owned 源码双方都构造两层堆对象，允许优化器正常消除；没有单边强制禁止分配消除。Rust owned 保留两次 `__rust_no_alloc_shim_is_unstable_v2` 调用，实际 shim 为 ret，仍计入该函数调用开销。Sharpest 不生成这两次调用。

scalar 双方展开四轮；主要循环都归约为乘 0x14641、加累积常数并截断到低 16 位。fields 也都展开四轮，但 Sharpest 为 319 B、Rust 为 303 B，存在控制流、指令选择和寄存器分配差异；当前没有“完全对齐”或“Sharpest 更快”的结论。owned 双方展开两轮，Sharpest 仍有自身指令调度差异。未添加特殊函数识别、强制内联或运行时借用表来匹配样例。

DLL 的整个 .text 分别为 607 B 和 4,104 B；Rust 包含 CRT 启动及相关 helper。该数字保留用于识别产物，不能以它证明语言整体体积或内存胜出。没有为本批运行计时，也没有把栈上保存寄存器与 LLVM alloca 混为一谈：fields 的实际机器码双方均保存若干非易失寄存器，Rust owned 另为 shim 调用分配栈帧。

两种实现、三个内核、七个 rounds（含 -1、0）和五个 seed（含 int 边界）共 210 个输出均通过。Python 核验器使用任意精度整数独立重算递推，并检查实现/内核/输入组合无缺漏或重复。

## 当前意义

RFC 0012 的静态来源局部不要求额外运行时别名槽，三个样例在双方均达到消除临时存储和对象分配的结果。39 个共用源码还通过 C# 输出、HIR 和 native O0/O2 路径核对，带观察器的原生产物验证真实对象身份、释放顺序、累计与峰值 payload；观察会阻止分配消除，其数字不能套用到这里的无观察器 DLL。

历史 Copy struct 稳态约慢 Rust 6.7%、borrowed 多进程约慢 6.5% 的证据继续保留。本批并未重测或消除这些差距，完整 Rust 性能/内存目标仍未验收；后续继续借用返回来源契约和真实分配/存活负载。
