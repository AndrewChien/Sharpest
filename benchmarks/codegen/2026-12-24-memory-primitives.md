# 原生内存辅助函数：Rust 主对照与链接修复

本轮补齐 Windows x64 的 memset/memcpy/memmove 静态链接。合法 `.sp` 填充循环经优化后曾报 memset 的 LNK2019；现生产 EXE/DLL 均显式提供相邻的 libcmt.lib 和 libvcruntime.lib，保持自定义入口和 `/nodefaultlib`。语言语义和 LLVM 发射器未改变。契约见 `docs/rfcs/0032-native-memory-primitives.md`。

证据冻结于 `benchmarks/results/2026-12-24-memory-primitives-win-x64/`，包含实际 `.sp` 输入、Sharpest/Rust O0/O2 DLL、EXE、IR、COFF、map、反汇编、全缓冲区摘要及独立校验脚本。Sharpest 为 LLVM 20.1.2，Rust 1.98.1 为 LLVM 22.1.8，CPU 均固定 x86-64；MSVC 为本机 14.51.36231，工具与两项静态库指纹已记录。不同 LLVM 的 O2 名称不表示相同优化管线。

## 正确性与实际堆

| 检查 | 每份原生产物 | 总计 |
| --- | ---: | ---: |
| 全缓冲区/边界/重叠移动 | 28,160 | 112,640 |
| 实际 `.sp` 或等价 Rust Vec 填充任务 | 910 | 3,640 |
| null 指针、零长度调用 | 3 | 12 |
| 生产 Sharpest EXE | 每优化级别一次 | 2 |
| 原产物堆观察 | 每实现/优化级别 18 份 | 72 |

四份主要产物为 Sharpest/Rust × O0/O2；Sharpest 的后端压力和源码任务分别位于独立 DLL。88 个长度、32 个偏移、两端布局与五种操作形成 28,160 项。保留页围住提交缓冲区，调用后检查源/目标全部字节；Python 从初始模式和移动定义独立重建每个摘要，拒绝漏项和重复项。源码任务的两端 16 B 哨兵参与 checksum，Python 使用独立求和公式。最大长度为 262,144 B，未覆盖全部内存辅助函数阈值和 CPU 分支。

有效长度 n 的堆观察中，双方均分配/释放一个 n+32 B 缓冲区；n=0 仍有 32 B 哨兵，n=-1 不分配。Sharpest HeapAlloc flags 为 8、Rust 为 0；结束时均无活跃块或请求字节。HeapSize 不是 allocator 元数据或进程提交量，本轮不提供整体内存验收。

## 实际代码与依赖

O2 `.sp` 填充循环的 codegen.ll 保留 llvm.memset，COFF 继续引用外部 memset，当前链接成功包含静态实现。后端 map 显示 memset 来自 libvcruntime:memset.obj；memcpy 与 memmove 共用 libvcruntime:memcpy.obj 内地址。Rust 原始内存包装也实际调用对应辅助函数，源码 Vec 任务保留真实分配和填充。

Sharpest 源码任务 DLL 的 .text 为 O0 1,775 B / O2 1,592 B；三个后端导出合计模块 .text 为 2,765 / 2,717 B。这些数字包含被选中的辅助函数、内部任务和对齐，不能当作单个导出成本。O2 source_fill 对应的 PE .pdata 范围为 Sharpest 527 B / Rust 618 B，不包括独立 helper；O0 Sharpest 导出仅为 15 B 调用包装，也不等于完整实现大小。Rust DLL 同时包含四个导出、启动和不同依赖，不能直接用其完整模块大小证明 Sharpest 体积胜出。

实际 Sharpest DLL 入口为零；EXE 入口非零并来自 sharpest_entry。源码 DLL/EXE 仅导入 KERNEL32，纯后端 DLL 没有 DLL 导入，均没有 CLR 头。本轮未引入 GC 或 CRT 启动；静态 CPU 分派数据被按需拉入。

map 与实际 PE 数据显示 __isa_available=1、__isa_enabled=2、__isa_inverted=UINT64_MAX，memset 两项阈值为 524,288 和 33,554,432 B。没有运行 CRT 的 CPU 初始化，当前使用 SSE2 默认分派状态；不能假设与 Rust 已初始化运行库具有相同快速路径。下一步若针对这些 helper 调优，需要计时并核对部署 CPU 契约。

既有 26 个 EXE 与两份字符串 DLL 已按相同当前输入重建：与 1f32aa0 对应归档相比，所有 .text 和导入表相同；两份 DLL 的导出 RVA 也相同，.text 分别为 3,181 和 6,934 B。本轮不重跑字符串计时，也不宣称新的速度收益；上一轮当前/Rust 几何耗时比 1.2879、长比较约 2.04 倍的失败门槛继续保留。

## 回归与证据自检

完整 `eng/verify.ps1` 以 Release 构建通过，零警告、零错误；5,343 项测试全部通过，零失败、零跳过，26 个原生示例执行正确。新增八项专项在完整回归前单独通过。两组程序集及源码指纹保存在归档；当前 CLI、测试和本轮原生宿主使用同一编译器程序集。

28 种破坏检查在 Python 普通和 -O 下全部拒绝。破坏程序重新计算被修改报告的指纹，继续检查全缓冲区结果、缺失/重复项、长度/偏移/填充值/移动距离、错误映像、null/页面声明、堆分配/释放/残留、错误 EXE 输出、CPU 设置、PE 入口/CLR、分派数据与错误静态库提供者。不能用关闭 assert 的方式绕过核验。

原始链接失败对象和 prototype 链接产物保留。首轮专项构建曾误用不存在的测试特性，修正后八项通过；首次采集在完成四份内存检查后因 PowerShell 保留变量 Host 中断，原始日志保留。第二轮完成正确性采集；最终轮补存 observer 和分派/符号证据，作为正式归档输入。这些重复采集没有产生计时结论。

```powershell
./eng/verify.ps1
./eng/memory-primitives-codegen.ps1 -OutputDirectory artifacts/new-memory-primitives
py -X utf8 eng/verify-memory-primitives.py artifacts/new-memory-primitives
py -O -X utf8 eng/test-memory-primitive-evidence.py artifacts/new-memory-primitives
py -X utf8 benchmarks/results/2026-12-24-memory-primitives-win-x64/verify.py --worktree
```

Rust 仍是性能、内存和代码生成主对照；本轮完成的是合法程序的链接与正确性验证。整体性能/内存、编译速度及 E06 真实迁移尚未验收。
