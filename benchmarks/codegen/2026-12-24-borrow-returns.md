# 借用返回：直接对齐 Rust 的代码生成

日期：2026-12-24。主参照为 Rust。本批验证单一输入、固定路径的借用返回及代码生成，没有新增计时或进程内存结论。

## 配置与证据

入口为 `pwsh -NoProfile -File eng/borrow-return-codegen.ps1 -OutputDirectory benchmarks/results/2026-12-24-borrow-returns-final-win-x64`，独立复核为 `py eng/verify-borrow-return-codegen.py benchmarks/results/2026-12-24-borrow-returns-final-win-x64 --save`。已有结果目录拒绝覆盖；复核已有数据时省略 --save，重建使用新目录。

`summary.json` 保存 52 项 SHA-256、工具链、输入和原生产物副本。目标固定 Windows x64/x86-64，Sharpest LLVM 20.1.2/default<O2>/目标机器 Default（2）；Rust 1.98.1/LLVM 22.1.8、edition 2024、opt-level=2、panic=abort，无 LTO/PGO。双方前端、LLVM 版本和成本模型不同，不要求机器码逐字节相同。

`native/codegen/*.disasm.txt` 来自本批实际 DLL 的 dumpbin。PE 文件的指纹与反汇编 manifest 核对；Rust `.ll`/`.s`/DLL 由同一次 rustc 调用生成，Sharpest 保存输入 `.ll` 与优化后 `.codegen.ll`。输入 Sharpest IR 确实含 `ptr` 返回和调用，未用静态路径替换实际调用。

三个内核刻意沿用 ref-locals 实验相同的 C ABI、递推和输入集合，使借用返回的代码生成可与已有局部语法观察比较。复用原有探针和 Python 任意精度 oracle，新增核验器另检查真实返回指针和优化后无残留存储。核验器及其共享依赖都随证据快照保存。

## Rust 主对照结果

| 内核 | 借用返回场景 | Sharpest 热点范围 / 字节 | Rust 热点范围 / 字节 |
| --- | --- | --- | --- |
| scalar | 可写标量 accessor、递归只读返回 | RVA 1000–1064 / 100 B | RVA 1200–1268 / 104 B |
| fields | Copy struct 的 X/Y 字段 accessor | RVA 1070–1120 / 176 B | RVA 1000–112F / 303 B |
| owned | Holder→Owner→Node 的转发字段返回、只读根句柄返回 | RVA 1120–11CF / 175 B | RVA 1130–11F2 / 194 B |

范围为半开区间，不含函数之间的对齐。Rust fields/owned 由 PE `.pdata` 交叉确认；其他边界根据导出入口、实际指令和最后 ret 确认。函数代码字节数不等于耗时、部署闭包或应用存活内存。

双方三个优化热点均无 alloca、load 或 store，也无实际分配/释放。owned 源码双方都构造 Holder 和 Node 两个堆对象，允许各自优化器正常消除；没有单边禁止分配消除。Rust owned 仍保留两次空 `__rust_no_alloc_shim_is_unstable_v2` 调用，实际 shim 为 ret，相关调用和栈帧仍计入机器码。

scalar 双方展开四轮，主循环均归约为乘 0x14641、加累积常数并截断到低 16 位。fields 中 Sharpest 展开两轮、只使用易失寄存器，Rust 展开四轮并保存六个非易失寄存器；这解释当前代码大小的一部分，不能据此判断哪方吞吐更高。owned 双方展开两轮，仍有调度和寄存器差异。

Sharpest 整个 `.text` 为 463 B，Rust 为 4,104 B，后者含 CRT/helper。这些数字用于识别产物，不作为语言整体体积胜出的证据。Sharpest 本批 fields 的 176 B 与上一轮局部版本的 319 B 来自不同源码形态；算法相同仍不足以把差异归为普遍性能收益。

两种实现、三个内核、七个 rounds（含 -1、0）及五个 seed（含 int 边界）共 210 个输出全部通过。Python 核验器逐项重算，检查实现、导出、输入组合无缺漏或重复，并核对全部保存指纹。

初批 `2026-12-24-borrow-returns-win-x64` 和最终批次分别保留。首次完整回归唯一失败为旧的“ref 返回尚不支持”负例；将它更新为局部地址逃逸负例，并补充位置诊断文本后重跑。初批失败日志/TRX 保存在 verification-attempt/；最终完整回归为 2,358 项和十二个原生示例通过；最终批次 verification/ 保存最终受测源码、测试 DLL、日志、TRX、文档及逐项指纹，并核对全部 25 项编译器源码/工程/锁文件与代码生成批次一致。两批双方各自的 .text SHA-256 相同，均未计时。

另重编既有整数/结构体、六项对象和 ref 局部套件；Sharpest 整个 .text 分别为 482、1,715、607 B，与各自保存的历史产物逐字节相同。regression/ 保存重建脚本、源码、实际 DLL/IR、历史双方 DLL 与逐项指纹；这项检查用于排除当前改动的机器码回归，不产生新的运行时间结论。

## 语义及限制

RFC 0013 将实际调用返回地址与规范所有权路径分别保存；只对结果来源参数撤销 nocapture，并为 `in class` 根位置返回传入调用者句柄地址，避免返回被调函数的临时槽。O0 原生和包含其他调用/堆临时值的正例负责覆盖未被优化掉的真实地址路径。

52 个共用源码案例进入 C# 输出、HIR 与 native O0/O2 四条路径，另有逃逸/readonly/冲突负例、参数恢复状态、资源顺序、ABI 和区间分析回归。带观察器的原生产物验证真实堆事件，会阻止分配消除；其分配/存活 payload 数字不能套用到这里无观察器的 DLL。

本轮只开放单一 in/ref 输入的同一固定路径。多输入来源、按运行时条件选择不同返回字段、ref 重新绑定、跨包契约和完整健全性评审仍未完成。历史 Copy struct 稳态约慢 Rust 6.7%、borrowed 多进程约慢 6.5% 的证据继续保留，本批未重测或消除这些差距。
