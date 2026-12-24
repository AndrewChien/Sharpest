# RFC 0032：Windows x64 原生内存辅助函数

状态：已接入当前 Windows x64 后端；整体性能、内存和平台验收继续进行。

RFC 0031 的常量填充回归暴露了链接缺口。合法 `.sp` 循环经 LLVM 优化可产生 `llvm.memset`，对象写出再将它降为外部 `memset` 调用。此前生产链接只显式提供 kernel32.lib 和 libcmt.lib，本机报 LNK2019。通过改变测试数据避免优化不能解决这个问题。原始失败对象、IR 和日志保留。

## 链接契约

EXE 和 DLL 两个生产入口均显式提供同一 MSVC x64 库目录中的 `libcmt.lib` 和 `libvcruntime.lib`。链接器按实际未解析引用取出成员；继续 `/nodefaultlib`，不添加完整 CRT 启动。后续 RFC 0035 已按最终 COFF 实际引用增加最小 CPU 启动对象；不需要检测的 EXE 保留 `sharpest_entry`，DLL 保留 `/noentry`。当前安装的 MSVC 14.51.36231 符号表和实际 map 确认，memset 来自 libvcruntime:memset.obj，memcpy/memmove 来自 libvcruntime:memcpy.obj，后两者在该实现共用地址。CPU 分派数据来自 libcmt:cpu_disp.obj。

辅助库仍通过 `NativeToolchain.RuntimeLibraryPath`、`SHARPEST_NATIVE_RUNTIME_LIB` 或链接器标准目录定位 libcmt.lib，再要求其相邻存在 libvcruntime.lib。不增加公共配置或构造参数；既有两参数 NativeToolchain 继续可用。两入口在创建输出目录或写出 IR/对象之前检查库存在性。自定义库目录须同时包含这两个同版 x64 库，不能只复制 libcmt.lib。

链接输入不等于整库进入产物。不使用这些辅助函数的现有 26 个 EXE 和两份字符串基准 DLL，其实际 .text 与导入表均与父版本逐字节一致。构建环境现在仍须具备这两个库。

## 正确性验证

真实 `.sp` 用例先初始化字节数组，再通过偏移 16 的 Span 填充内部范围，最后校验整数组；前后各 16 B 哨兵参与结果。O2 产物必须实际保留 llvm.memset。生产 EXE/DLL 在 O0/O2 下执行，源码 DLL 每份核验 910 个结果，包括无效长度和有符号填充值边界。

后端压力输入直接使用动态长度、align 1 的 LLVM memset/memcpy/memmove；它没有给 Sharpest 增加 FFI 或不安全源码能力。88 个长度覆盖 0–65、常用块边界的前后值、页边界及 262,144 B。每个长度覆盖 32 个起始偏移、两种靠近边界的位置，以及填充、跨缓冲区复制、两方向重叠移动和自移动，共 28,160 项。填充值涵盖负数、0、127/128、255/256 和 int 极值；移动距离为 1–31 B。

两个缓冲区各由 VirtualAlloc 保留，在中间提交读写页，两端保留不可访问页。每项调用后核对完整源/目标提交区，连同哨兵计算 SHA-256；Python 独立构造预期字节并复核摘要。每份映像还实际调用三项 null/零长度操作。该测试固定 4,096 B 页面，最大长度 262,144 B；不声称覆盖所有长度或 ISA 分支。

Rust 1.98.1、x86-64、opt-level=0/2、panic=abort 的等价 DLL 是主对照。原始指针包装在零长度时先返回，以满足 Rust API 的指针前提；真实源码任务采用 Vec、slice.fill 和相同结果定义。四份原生产物共验证 116,280 项结果和 12 次 null/零长度调用；BCL 和 Python 仅作独立正确性 oracle。

72 次原产物堆观察覆盖两优化级别、双方、六种长度和三种填充值。有效长度 n 时双方均一次 n+32 B 请求、一次释放，无残留；无效长度不分配。Sharpest 请求 HeapAlloc flags 8，Rust 为 0。请求量、HeapSize 和完整进程内存分别解释，当前结果不构成总体内存验收。

## 分派状态与成本边界

本 RFC 原链接轮次没有运行 CRT CPU 初始化；这些历史后端 DLL 保持原字节。在其 map 与 PE 数据中，__isa_available=1、__isa_enabled=2、__isa_inverted=UINT64_MAX；memset 快速字符串/非临时阈值分别为 524,288/33,554,432 B。这是当前静态库的 SSE2 默认状态，验证器检查实际映像字节，不假设已经按运行主机选用 AVX/ERMS。以后更换运行库或添加 CPU 初始化必须重验依赖和成本。

本轮是链接正确性修复，没有计时。Rust cdylib 包含自己的启动与动态运行依赖，Sharpest 使用静态辅助函数与自定义入口，两边完整 DLL 大小不能直接作为体积或内存胜出证据。O2 源码任务导出的 .pdata 范围为 Sharpest 527 B、Rust 618 B，不含独立 helper，也不证明执行更快。叶子跳转包装没有 .pdata 时不猜测函数大小。

完整回归 5,343 项、26 个原生示例通过；新增八项专项覆盖生产入口、后端边界、相邻库缺失提前失败和含空格的重定位目录。28 种证据破坏检查在普通 Python 和 -O 下均拒绝，包括重新计算文件指纹后仍错误的数据、PE、分派状态和符号提供者。复现、实际产物及限制见 `benchmarks/codegen/2026-12-24-memory-primitives.md`。

后续独立 CPU 分派诊断已完成，见 `benchmarks/codegen/2026-12-24-cpu-dispatch.md`。同一诊断 DLL 在调用 MSVC 检测前后进行干预，实际数据与机器码表明本机可启用 AVX2/增强字符串路径；长二元连接差距明显收窄。后续 RFC 0035 已将按需初始化接入生产 EXE/DLL，并完成首次调用、并发、启动/体积与 Rust 时序对照；具体触发条件和边界以该 RFC 为准。旧 CPU 实际执行与普通追加的布局回退仍待处理，见 `benchmarks/codegen/2026-12-24-cpu-startup.md`。历史无入口后端诊断产物继续保留默认数据，不能与新生产加载后的状态混淆。
