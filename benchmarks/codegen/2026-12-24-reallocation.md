# 集合缓冲区重分配与 Rust 主对照

日期：2026-12-24。RFC 0020 接通 Windows x64 的非空 List 扩容与 IntoArray 缩容。Rust 为性能、内存和机器码主对照；旧 Sharpest 只用于评估本轮变化。全语言验收仍未完成。

## 保存的实现与工作负载

主批次为 `benchmarks/results/2026-12-24-reallocation-win-x64`。grow 从空 List<int>/Vec<i32> 逐项追加运行时指定数量，之后读取全部元素求加权和；shrink 先保留 2×Count+1 个元素容量，加入 Count 项，消费为精确长度数组/Box 切片，再读取全部元素。正式路径保留实际堆分配及重分配；不以资源观察版计时。没有修改 Rust 的正常集合 API 或限制任一实现的分配消除。

保存当前 Sharpest、Rust 1.98.1（LLVM 22.1.8）及上一提交 07a423c 的实际编译产物。旧编译器在独立稀疏工作区由该提交源码构建，编译相同新负载；`before/` 保存其源码、实际 DLL、IR、反汇编和指纹。当前 Sharpest 使用 LLVM 20.1.2。双方目标 Windows x64 / x86-64，O2，无 LTO/PGO。环境信息见 environment.json。

主批次独立核对 140 个边界输出与 57 项源码/产物指纹。三个补充批次 `2026-12-24-reallocation-{lists,into-array,iteration}-win-x64` 各保留对应 Rust 主对照，合计再核对 560 输出；四组共 700 输出。

## 实际代码生成

当前 Sharpest 的 grow/shrink 优化 IR 均无 alloca，调用 sharpest_realloc；wrapper 实际调用 HeapReAlloc，检查失败后才允许安装返回指针。模块不再发出用于集合的显式 memcpy 或相应本机实现。Rust 的实际优化模块同样调用其 realloc runtime。不能从单个 realloc 调用推导 allocator 内部没有复制或没有临时峰值。

实际 PE unwind 表中的 grow/shrink 范围分别为当前 Sharpest 318/378 B、Rust 317/462 B、旧 Sharpest 355/463 B；不含独立 allocator/helper。`inspect-functions.py` 从实际 DLL 的 .pdata 读取范围，`inspect-reallocation.py` 复核 IR/PE 契约。这些字节数不作为速度证明。

七套非集合历史机器码的整个 .text 逐字节不变：steady 482 B、owned 1715 B、ref-locals 607 B、borrow-returns 463 B、arrays 694 B、spans 937 B、owned-arrays 860 B。受本轮影响的集合/转换/迭代套件使用新的 Rust 对照批次，不声称其机器码不变。

## 独立进程耗时

完整回归结束后单独采样。三种实现每种七个独立进程，共 21 个；按三种顺序轮换形成七个时间块，每个进程只加载一个被测 DLL。每个案例预热 10 次，15 个样本，每样本 32 次调用；计时外逐次核对输出，保存 40,320 个计时输出。案例顺序按固定种子交错。动态加载、宿主编译、预热和输出校验不计入内核时间，委托调用及输出写入数组计入双方时间。

表中 ms 是每个进程样本中位数再取七进程中位数的批耗时。比值是同一时间块内进程中位数比的几何均值，不等于表中两个中位数直接相除。上界采用 20,000 次固定种子进程块 bootstrap，对四案例×两对照共八项作 Bonferroni 单侧 95% 家族校正；只有七个时间块且来自同一机器，属于探索证据。

| 案例 | 元素数 | Sharpest ms/32次 | Rust ms/32次 | 旧 Sharpest ms/32次 | Sharpest/Rust 比值 / 上界 | Sharpest/旧版 比值 / 上界 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| grow | 257 | 0.0223 | 0.0235 | 0.0228 | 0.9549 / 1.0827 | 1.0389 / 1.1758 |
| grow | 65,536 | 1.7388 | 2.1056 | 3.1811 | 0.8266 / 0.8454 | 0.5493 / 0.5619 |
| shrink | 257 | 0.0134 | 0.0142 | 0.0144 | 1.0110 / 1.1624 | 0.9899 / 1.1662 |
| shrink | 65,536 | 1.5471 | 1.8601 | 2.1526 | 0.8359 / 0.8445 | 0.7177 / 0.7278 |

65,536 元素时，Sharpest 相对 Rust 的耗时约低 17.3%/16.4%，相对旧版约低 45.1%/28.2%；本批对应校正上界均低于 1。257 元素时，两项与两种对照的上界均跨过 1，不能确认提速；grow 的相对旧版点估计约慢 3.9%，原始结果保留。该结果不保证所有大小、元素、对象寿命或机器都改善，不覆盖 GC 实现比较。

## 资源证据与限制

3,588 项完整回归和 18 个原生示例通过。79 条手写资源轨迹在 O0/O2、真实 HeapReAlloc/必定搬迁测试分配器四种组合执行，共 316 次轨迹，核对实际指针替换、有效前缀、拥有元素恰好清理一次、提前退出和释放。增长尾部填入 0xA5；另有两项独立 HIR 字节计数和四项原生失败注入检查。

资源结果新增 ReallocationCount / TotalReallocatedPayloadBytes；独立分配、重分配和释放分开报告。例：int 容量 1，追加 5 项再消费缩容，当前为一次初始分配、四次重分配、一次最终释放；初始请求 4 B，重分配请求累计 76 B，API 返回后的 live payload 峰值 32 B。该指标看不到 HeapReAlloc 内部瞬间的新旧块、堆大小分级或保留页，不把它当作进程内存下降证明。必定搬迁分配器也只作正确性测试。

没有新增独立进程内存测量。Rust Vec/Box 与 Sharpest List/数组的长度、容量字段 ABI 和 allocator 协议仍不同。其他元素类型的初始增长容量、借用 foreach、集合借用视图、用户泛型、共享图和真实模块继续建设；历史 Copy struct 约慢 Rust 6.7%、borrowed 递归多进程约慢 6.5% 的结果继续保留。

## 复核

```powershell
py eng/verify-reallocation-codegen.py benchmarks/results/2026-12-24-reallocation-win-x64
py benchmarks/results/2026-12-24-reallocation-win-x64/inspect-functions.py
py benchmarks/results/2026-12-24-reallocation-win-x64/inspect-reallocation.py
py eng/analyze-reallocation.py benchmarks/results/2026-12-24-reallocation-win-x64
py benchmarks/results/2026-12-24-reallocation-win-x64/verification/verify.py
```

重建使用 eng/reallocation-codegen.ps1；有 before/ 实际旧版 DLL 后可用 eng/measure-reallocation.ps1 在新目录中采样。verification/ 保存完整日志、TRX、测试/实现/文档源码、编译器身份和全部相关证据的 SHA-256。最初基线构建误用了 build --locked-mode，已改为 restore --locked-mode 后 build --no-restore，失败命令日志保留，不计作通过证据。
