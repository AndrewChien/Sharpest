# 2026-12-24：复用字符串缓冲区的追加与 Rust 主对照

本轮接通 `string += string` 的源码、两阶段借用、LIR、参考执行器和 Windows x64 原生路径。普通追加直接对照 Rust `String::push_str`，自身追加对照 `String::extend_from_within(..)`；.NET BCL 和 Python Unicode codec 只作独立正确性 oracle。本批保存实际代码和堆调用，不包含计时或总进程内存验收。

## 行为与实现

左侧位置先求值一次，再求右侧；右侧借用已有有效 UTF-8，不消费输入。支持自身追加、字段、数组/List 元素、ref 参数及固定来源借用返回。右侧可以读取旧内容并构造独立后缀，但不能消费或替换左侧。活跃的字节视图和长期只读借用仍阻止写入；最后使用后可以追加。赋值表达式继续遵守原有移动/借用规则。

空后缀不分配、不扩容，仍求值并验证两侧初始化。非空后缀先用 i64 求总长度，超过 int.MaxValue 时在任何分配/复制前退出 70。容量足够时只复制尾部；不足时容量按 `min(int.MaxValue,max(8,required,2*capacity))` 增长。动态缓冲区使用 HeapReAlloc，静态/空来源首次分配并复制旧前缀。未初始化备用区域不属于可见文本，AsBytes、RuneCount、内容比较和二元连接只读可见前缀；不重复验证 UTF-8。

自身追加的源指针必须随 realloc 搬迁更新。仅当旧容量非零且数据指针相等时重定向；两个静态字符串即使共享起始地址，也可能长度不同，仍须从原始只读数据复制后缀。内部非拥有快照只存在于结束右侧临时借用、激活左侧独占借用和追加之间，中间没有用户代码或拥有值清理。完整契约见 RFC 0034。

## 正确性与资源

33 个共用程序在独立 HIR 与原生 O0/O2 中核对内容、求值顺序、移动结果、来源视图及自身追加。另有九个负例、两项原生批量 oracle、两项无拥有槽的运行库检查、六项溢出/初次分配失败/重分配失败检查，以及两项强制静态地址共享的检查。最新专项合计 120 项全部通过；长度溢出注入会让意外分配产生不同退出码，避免用巨型分配失败冒充上限检查。

十条手写资源轨迹并入既有原生观察，在 O0/O2、正常/强制搬迁分配器四种组合检查。备用区域填充 0xA5，核对可见长度、扩容、临时值和恰好一次最终释放；独立 HIR 资源模型另记初次分配、realloc 目标请求量和存活 payload。自身扩容同时覆盖原地址复用与必定搬迁。

AppendKernels.sp / append.rs 包括空初值循环追加、循环二元连接后赋回、动态初值自身追加和动态初值追加固定后缀四个导出。一般规模覆盖 0–129、191/192/193、255/256/257、511/512/513、1024、4096；自身追加覆盖 0–12 和 16 次倍增。四种文本为 ASCII、中文、emoji 及组合符号/NUL。每侧 1,748 个输出、合计 3,496 个输出通过独立 oracle；原生 O0/O2 专项也各独立验证 1,748 个输出。

128 份 IAT 观察覆盖双方四个内核及各自四档规模。全部分配、释放、realloc、请求量、flags 和峰值符合手写预期，无残留块。下表为 count=257、kind=2（每次一个四字节 emoji），Sharpest 与 Rust 的观察值相同：

| 内核 | 初次分配/释放 | realloc 次数 | 初次请求总量 | realloc 目标请求总量 | 峰值存活请求 |
| --- | ---: | ---: | ---: | ---: | ---: |
| append / push_str | 1 / 1 | 8 | 8 B | 4,080 B | 2,048 B |
| concat_loop / 借用切片 concat | 257 / 257 | 0 | 132,612 B | 0 | 2,052 B |

count=65,536、kind=2 的追加在两侧均为一次初次分配、15 次 realloc、一次最终释放；初次请求 8 B，realloc 目标请求总量 524,272 B，最终容量和峰值存活请求均为 262,144 B。由此确认容量复用改变了分配行为；不能据此直接推导速度比。

realloc 目标请求量不是实际复制量；峰值存活请求不含 allocator 元数据、原地扩容/搬迁的内部瞬时占用、提交页、调用栈或进程工作集。二元连接循环的独立结果语义与可复用拥有缓冲区的追加不同，二者分别与等价 Rust 路径配对。

## 实际机器码

固定 x86_64-pc-windows-msvc、通用 x86-64 CPU，Sharpest LLVM 20.1.2 default<O2>，Rust 1.98.1 / LLVM 22.1.8、opt-level=2、panic=abort。IR、Rust 汇编和反汇编来自实际链接并执行的同一对 DLL，双方优化器版本仍不同。

| 导出 | Sharpest 实际函数范围 | Rust 实际函数范围 |
| --- | ---: | ---: |
| append | 521 B | 456 B |
| concat_loop | 405 B | 516 B |
| self_append | 441 B | 396 B |
| dynamic_append | 537 B | 481 B |

表中为 PE .pdata 定义的导出所在函数范围，包含观测散列及内联代码，不含被调用 helper。Sharpest append/self_append 位于 RVA 0x1280/0x1630，Rust 对应为 0x1340/0x1910。Sharpest drop、未初始化分配和 realloc helper 分别位于 0x1040/0x1070/0x10B0，范围为 46/51/59 B；本 DLL 的 memcpy 位于 0x1A40、1,661 B。Rust 的增长 helper 位于 0x14880、108 B。

实际产物保留动态容量判断、增长和尾部复制。Sharpest 普通追加仍包含适用于静态来源、自身来源及 i32 长度上限的通用分支；Rust 把部分增长逻辑留在 helper 内。两侧导出内联边界和散列代码也不同，不能按导出字节数推断追加吞吐。动态初值仍经过双方各自的 UTF-8 验证，追加结果不再次验证。

Sharpest/Rust 的 .text 为 4,285/84,136 B，DLL 文件为 8,704/118,272 B。Sharpest 只导入 KERNEL32，Rust 还带标准库/CRT 依赖；这些文件大小和函数范围不能代替完整部署闭包体积、运行速度或进程内存测量。

## 验证与重放

执行完整 eng/verify.ps1，Release 构建零警告、零错误，5,594 项测试全部通过，零失败、零跳过，26 个原生示例通过。120 项追加专项此前另行通过；25 个未修改示例与父归档的 .text 逐字节和导入库列表一致，strings 示例加入循环/自身追加并保存前后指纹。

冻结目录为 benchmarks/results/2026-12-24-string-append-win-x64/。独立验证器核对完整文件集和 SHA-256、逐项输出与覆盖、堆请求直方图、realloc、无残留块、实际 PE 导出范围及代码生成 DLL 身份；`--worktree` 额外核对实现源码快照。完整归档保存回归 TRX、26 个示例、编译器程序集、脚本和本报告。普通离线、--worktree 和 Python -O 复核均通过；18 种重新计算指纹后的证据破坏在普通 Python 和 -O 下均被拒绝，覆盖结果、堆调用、realloc、真实 DLL、回归 TRX 和示例机器码。所有检查使用显式异常，不依赖 Python assert。

~~~powershell
./eng/verify.ps1
./eng/string-append.ps1 -OutputDirectory 'artifacts/new string append'
py -X utf8 eng/test-string-append-evidence.py 'artifacts/new string append'
py -O -X utf8 eng/test-string-append-evidence.py 'artifacts/new string append'
py -X utf8 benchmarks/results/2026-12-24-string-append-win-x64/verify.py benchmarks/results/2026-12-24-string-append-win-x64 --worktree G:/Sharpest
py -O -X utf8 benchmarks/results/2026-12-24-string-append-win-x64/verify.py benchmarks/results/2026-12-24-string-append-win-x64
~~~

首批采集在原生输出和堆观察完成后遇到 RFC 快照路径拼写错误，仅恢复元数据尾段；原始批次保留于 artifacts。修正后的入口在含空格的新目录完整重跑成功，双方各自的整个 .text 与首批逐字节相同；本次冻结采用完整成功批次，不重新生成其原生证据。

本轮没有宣称比 Rust 或 GC 实现更快。下一步应固定追加任务的配对时序与独立进程内存观察，再结合真实文本模块决定是否优化增长 helper 或融合连接链。字面量折叠、插值/格式化、UTF-16 边界、E06 迁移，以及整门语言的性能、内存和编译时间目标继续进行。
