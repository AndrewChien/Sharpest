# 调用者缓冲区中的 UTF-8 Int32 记录

Sharpest 普通源码库及 Rust 标准库对照接收相同的真实 C ABI `pointer, int32 byte_length, int32 part`。输入由宿主显式固定，正长度区域在调用期间保持可读且无并发写入。双方只读解析，不复制或取得输入所有权。文法和边界见 [RFC 0041](../../docs/rfcs/0041-readonly-buffer-exports.md)。

探针保存每次输入及四个结果字段：success、sum、count、errorOffset；每个字段通过独立调用获得。二进制记录为小端 Int32 输入长度、对应原始字节及四个小端有符号 Int32。它覆盖 UTF-8 标签、LF/CRLF、失败行、累计溢出、所有单字节标签/值、确定性生成多行输入、变异输入及长标签/前导零。

从仓库根目录执行，收集入口要求不存在的新目录：

```powershell
py -X utf8 eng/int32-records.py artifacts/record-evidence
py -X utf8 eng/verify-int32-records.py artifacts/record-evidence --worktree --damage-checks
```

固定 Windows x64、Rust 1.98.1 / LLVM 22.1.8、Sharpest LLVM 20.1.2、x86-64、O0/O2、无 LTO/PGO。实际 .NET 文件宿主另对四种原生配置运行 sample、empty、invalid 和 overflow 文件。C# 参考适配器把外部指针复制到 byte 数组后运行相同 `.sp` 库，只用于结果核验；该复制不能用于衡量原生 ABI 的零拷贝成本。

本入口不计时、不测完整进程内存；生成代码、IR 与导入检查仅证明本产物的调用路径和依赖范围。冻结工程门禁、旧整数 ABI 对照与证据清单随专题档案保存。此示例是可运行的 .NET 原生模块采用路径，不是外部真实项目迁移完成证据。

宿主另以独立进程运行保护页探针：把原始输入放在只读页面，两侧禁止访问，分别靠左/靠右放置有效记录和非法尾字节。它检查四种原生配置，验证只读访问和边界；保留逐案例长度、位置、输入摘要及结果。

## 运行成本与进程内存

以下入口直接复用上述冻结批次的实际 DLL，不重编译内核；从仓库根目录执行，输出目录必须尚不存在：

```powershell
py -X utf8 eng/measure-int32-record-costs.py artifacts/record-costs
py -X utf8 eng/check-int32-record-costs.py artifacts/record-costs --worktree
py -X utf8 -O eng/check-int32-record-costs.py artifacts/record-costs --worktree
```

六种记录类型各有 8/512/32,768 条三档输入，另有空调用诊断。每个完整结果由四次同步 C ABI 调用获得，双方的全部重扫和返回值捕获都计入耗时；文件读取、固定、加载、校验和编码在计时之外。每方七个独立进程、每进程每项十二批；原始逐次结果随 gzip JSON 保存。主几何均值预先限定十八个非空案例，十九个单项加总体共二十项分别校正。宿主锁定 .NET 10.0.10，关闭分层编译及动态 PGO。

另以 21 个独立进程对照仅读取/固定输入的空宿主、Sharpest 与 Rust，保留输入仍存活时的五阶段工作集、私有提交和峰值。Rust 模块的 HeapAlloc/HeapReAlloc/HeapFree IAT 观察有独立正向控制，控制操作不计入解析器计数；Sharpest 的导入与完整 IR 证据单列。当前批次上界未通过探索门槛，不能据接近 1 的点估计宣称 Rust 性能达标；结果与限制见[记录解析成本专题](../../docs/2026-12-25-记录解析成本.md)。

## 同进程调用路径诊断

新增 [paired-host](paired-host/README.md)，让每个进程同时加载两方冻结 DLL，按固定种子交错调用。Rust 原生宿主直接调用为本批核心成本主报告，.NET delegate/calli 用于采用边界诊断。十四个进程的全部逐次输出、CPU 时间、实际模块与循环入口均保存；原生非空总体上界 0.820750，但空输入仍明确慢于 Rust。新旧协议及测量单位不同，不能用两批比值之差宣称编译器提速；完整结果与复核见[记录调用路径专题](../../docs/2026-12-25-记录调用路径.md)。

## 单次结果接口

RFC 0042 新增 `SummarizeOnce` / `summarize_once`，通过三个 out int 在一次扫描后复制完整结果。`single-pass.rs` 提供等价 Rust raw-pointer 接口；`single-pass-host` 核对单次与旧四次接口的全部输入、独立输入/输出保护页、同址输出、输出覆盖输入及非法输出终止。入口为 `eng/copyout-records.py` 与 `eng/verify-copyout-records.py --damage-checks`，运行方法、证据和边界见[单次结果专题](../../docs/2026-12-25-单次记录结果.md)。该批只验证接口与结果，旧接口时序不能直接转用于新接口。

成本入口 `eng/measure-single-pass-costs.py` / `eng/analyze-single-pass-costs.py` / `eng/check-single-pass-costs.py` 复用该冻结 DLL，分别测量新旧接口的原生/委托/calli Rust 主对照，并补充 21 个独立原生进程内存记录。新单次接口非空原生总体 0.909566、上界 0.914553，空输入仍有差距；同一实现的扫描/调用协议收益单独报告，详见[单次记录成本](../../docs/2026-12-25-单次记录成本.md)和[宿主命令](paired-host/README.md)。
