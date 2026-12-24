# RFC 0025：Windows x64 大栈帧探测

状态：已接入当前 Windows x64 后端；完整语言与平台验收仍未完成。

RFC 0024 的 254/255 层 Option 单表达式在 O0 下暴露了既有链接缺口：LLVM 为大栈帧生成 `__chkstk` 调用，EXE 与 DLL 链接命令却只提供了 kernel32.lib。发布优化恰好消除某些大帧，不能代替开发态和实际大帧支持。父版本失败证据继续保留。

## 链接契约

保留 LLVM 的探测及平台调用约定。两个生产链接入口均显式提供 MSVC x64 `libcmt.lib`，由链接器按未解析符号选择所需成员。继续使用 `/nodefaultlib`，EXE 仍进入 `sharpest_entry`，DLL 仍为 `/noentry`。本轮没有添加 CRT 启动、CLR 或 GC。

辅助库依次取自 `NativeToolchain.RuntimeLibraryPath`、环境变量 `SHARPEST_NATIVE_RUNTIME_LIB`，再由 MSVC 的 `bin/Hostx64/x64/link.exe` 推导同版本 `lib/x64/libcmt.lib`。Discover 返回已经解析的绝对路径；现有两参数工具链构造仍可使用标准目录推导。自定义布局须显式指定库。路径不存在时，在创建输出目录或发射文件之前给出包含覆盖变量名的诊断，不静默更换工具链。

这个库是构建输入，不是要求全量静态链接 CRT 的开关。实际依赖及被选择代码须按产物检查；未来后端生成更多辅助符号时，需要重新核对依赖闭包，不能把本次结果推广到所有程序。

## 可执行验证

新增十四项 Windows 测试，覆盖原始 254/255 层表达式在 O0/O2 的 EXE、255 层 DLL 导出调用、跨目录 EXE/DLL 及对象文件字节一致、无效显式辅助库路径提前失败、两参数工具链兼容，以及实际多页栈增长和六参数调用。现有同深度小栈帧 niche 边界回归继续保留。

多页用例直接给 NativeLlvm 输入 LLVM IR：保留对齐为 16 的 262,144 B 栈缓冲区，在中间和末尾写入整数，并将首地址传给 GetSystemTimeAsFileTime，使 O2 仍需保留大帧。只读取明确初始化的整数。六个 int 参数同时覆盖寄存器与栈传参，并验证负数、整数边界与回绕结果。这是后端压力测试，未向 Sharpest 源码开放 FFI、stackalloc 或新类型。

独立原生 EXE 在调用前后对同一 `StackHigh - 131072` 地址执行 VirtualQuery。两种优化级别都记录该页从 MEM_RESERVE（8192，保护 0）变为 MEM_COMMIT（4096，PAGE_READWRITE 4），并检查运算结果。实际 PE 初始栈提交小于该帧。原先尝试观察栈顶页的区域长度时，顶页区域没有变化，因而不能证明栈增长；该观测尝试的 IR、日志和产物保留，最终检查改为直接观察深层页面的状态。

PE 结构检查覆盖 x64、无 CLR，以及当前测试产物导入表为空或只含 KERNEL32.dll。没有测试自定义栈溢出恢复、fiber 或其他目标平台。

## Rust 主对照

相同任务的 Rust 对照使用 16 B 对齐的 MaybeUninit 缓冲区、同一 Windows API 和相同回绕计算。固定 Rust 1.98.1、x86-64、opt-level=0/2、panic=abort，不启用 LTO/PGO。实际 DLL 的二十四个结果由独立整数 oracle 复核。

本机实际链接的四个大帧 DLL 均使用相同的 78 B 探测辅助函数；其 SHA-256 为 `24BA2F8E6F97E3F8DEC9771F775F11294B7DA43BA09EFABBB1BD3C079AC25B6E`。函数中实际存在 StackLimit 读取和逐页探测，验证器会沿实际 call 目标检查，而不只搜索符号名。O0 的 `sub rsp` 大小双方均为 262,216 B；O2 均为 262,176 B，另有各自保存寄存器等帧成本。O2 任务函数 Sharpest/Rust 分别为 141/136 B，仍有算术调度与寄存器选择差别。

Rust cdylib 与 Sharpest `/noentry` 库的启动及导入闭包不同，因此整个 DLL 大小不作为本轮胜出证据。相同栈减量、相同探测函数和正确输出也不替代计时、进程内存、一般机器码质量或完整性能验收。

复现入口为 `eng/stack-probe-codegen.ps1`；离线复核使用 `eng/verify-stack-probes.py <结果目录>`，可加 `--worktree .` 核对源码身份。实际 IR、COFF、EXE/DLL、反汇编和观察值见 `benchmarks/results/2026-12-24-stack-probes-win-x64/`；本轮完整验证及既有机器码回归见 `benchmarks/codegen/2026-12-24-stack-probes.md`。
