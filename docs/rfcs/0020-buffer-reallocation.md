# RFC 0020：集合缓冲区重分配

日期：2026-12-24。状态：Windows x64 的非空 List 扩容与 IntoArray 缩容已实现。依赖 RFC 0017–0019；不增加语言语法。

## 行为与有效性

List 的 Count、Capacity、有效前缀、移动、借用和清理规则保持既有契约。容量为零时首次 Add 使用未初始化分配；已有非空缓冲区的扩容使用 sharpest_realloc，成功后安装返回的数据指针和容量，再写入新元素并增加 Count。现有增长规则为 0→4，其后翻倍并在 int.MaxValue 饱和，不把这一可观察策略悄悄改成 Rust 所有元素类型的策略。

IntoArray 在 Count==Capacity 时直接转交，在 Count==0 且有容量时释放备用存储；其他情况将非空存储重分配到 Count×元素步长。所有元素的所有权继续转交，不执行元素析构，也不再由编译器显式执行分配/复制/释放。

调用重分配器的指针必须非空、字节数必须正。不能把 HeapReAlloc 当作接受空指针的通用 realloc，也不能用零字节请求代替明确的空集合释放。当前元素对齐不超过 8 B，沿用进程堆支持的布局；过度对齐元素、allocator 参数和跨 allocator 搬运不在本 RFC 范围内。

[RFC 0093](0093-list-capacity.md) 的 EnsureCapacity 复用本协议，预留不改变 Count 或清理元素，已有容量足够时不调用 allocator。重分配可能保留地址，也可能搬迁。成功后仅返回的指针拥有存储，调用方不得再读取、释放旧指针或用它生成元素地址。活跃元素引用和视图仍阻止相关集合移动/扩容；最后使用后的静态权限恢复不等于原生地址稳定。

失败沿用退出码 70 的终止约定。先检查重分配结果，成功后才安装句柄；失败不把 null 当作有效存储，不尝试继续执行或展开用户清理。可恢复 OOM 与用户析构继续单独建设。

## Windows 与 LLVM 契约

运行时使用 GetProcessHeap / HeapAlloc(flags=0) / HeapReAlloc(flags=0) / HeapFree。增长的新尾部保持未初始化；只有 Count 项可作为有效元素读取或递归清理。缩容只保留有效前缀。HeapReAlloc 内部仍可能复制数据或暂时保留新旧分配，不能从一个 API 调用推导零复制、固定地址或完整峰值内存下降。

sharpest_realloc 的 LLVM 20 契约是 allocsize(1)、allockind("realloc,uninitialized")、与现有分配/释放一致的 alloc-family，旧指针参数标为 allocptr；不标记 readonly、不承诺所有调用返回新地址。只在模块使用 List 时发出该运行时。已移除集合路径独占使用的 llvm.memcpy 声明及本地 memcpy 实现。

依据：[HeapReAlloc 官方契约](https://learn.microsoft.com/en-us/windows/win32/api/heapapi/nf-heapapi-heaprealloc)、[LLVM 20.1 LangRef](https://releases.llvm.org/20.1.0/docs/LangRef.html#function-attributes)。

## 独立资源模型与测试

HIR 不预测物理地址，而为一个分配保持逻辑身份；大小调整更新缓冲区字段和请求字节，保留已有前缀。新增 ReallocationCount 和 TotalReallocatedPayloadBytes，Events 增加 resize:type#id:oldBytes->newBytes。

AllocationCount / DropCount 只计独立分配与最终释放，TotalAllocatedPayloadBytes 只累计初次分配请求；重分配请求单独累计。PeakLivePayloadBytes 是 API 返回后观察到的请求 payload 峰值，不包含 allocator 内部临时分配、大小分级、保留页、进程宿主或栈。历史分配/复制模型的资源计数保留在历史证据中，不能把两个定义直接当作进程内存 A/B。

原生资源测试在 O0/O2 各运行两种模式：真实 HeapReAlloc；以及在旧缓冲区仍存活时申请新缓冲区、搬运字节后释放旧缓冲区的必定搬迁测试分配器。后者验证数据指针确实替换，不能用其内部峰值为真实 allocator 下结论。两种模式都保留实际地址/请求字节/释放检查，增长尾部填入 0xA5，证明只使用有效前缀和只清理拥有元素一次。

79 条手写轨迹覆盖标量、bool、空 struct、唯一 class、内嵌拥有 struct、嵌套容器、连续扩容、缩容、消费迭代与提前退出。另有两项独立 HIR 字节计数检查和 O0/O2 的扩容/缩容失败注入。原有共享正例的分配预期按独立分配定义更新。

## Rust 主对照与限制

新增 benchmarks/reallocation 的 int 缓冲区动态增长和缩容负载，直接对照 Rust Vec / into_boxed_slice；同次保存优化 IR、实际 DLL 反汇编和布局。另复核已有 lists、into-array 和 iteration 三组 Rust 对照。性能比较使用实际上一提交编译器生成的同一输入负载，Rust 为主比较，旧 Sharpest 只用于衡量本轮变化。

本 RFC 不承诺所有程序提速或完整内存达标。代码生成、计时与统计边界、真实进程内存缺口及未解决的历史 Rust 差距见 benchmarks/codegen/2026-12-24-reallocation.md。集合借用视图、借用 foreach、用户泛型、共享图、真实模块与正式健全性评审继续建设。
