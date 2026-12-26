# 接口借用返回：Rust 主对照

从仓库根目录运行：

```powershell
pwsh -File eng/check-interface-borrows.ps1 -OutputDirectory artifacts/interface-borrows-new
py -X utf8 benchmarks/interface-borrows/verify.py verify artifacts/interface-borrows-new
py -O -X utf8 benchmarks/interface-borrows/verify.py verify artifacts/interface-borrows-new
```

需要本机项目固定的 .NET SDK／10.0.10 运行时、MSVC x64 工具、Rust 和 Python。输出目录必须不存在，探针不覆盖旧证据。Sharpest 固定默认 x86-64；Rust 使用 edition2024、panic=abort、单 codegen-unit、target-cpu=x86-64，分别构建 O0 和 O2，不启用 LTO／PGO。实际工具版本另存输出目录。

`Kernels.sp` 通过零大小 Selector 的多输入接口来源契约选择视图或静态空视图，取后缀并逐 UTF-16 码元计算32位折叠值；direct 导出执行相同的具体调用，作为静态分派的额外控制。owned 导出创建拥有缓冲区，通过泛型接口 getter 读取。Rust `reference.rs` 使用显式生命周期 trait 和相同的输入／折叠规则，拥有缓冲区为含 Box 切片的 Box 对象。

`verify.py` 生成确定性二进制输入，包含全部65,536个码元的正序／倒序数组、孤立代理项、NUL、代理对、固定种子随机数组、空／长度边界、两来源选择及两种静态空模式、首／中／末后缀。拥有缓冲区另覆盖长度0至4096和包括 Int32 极值的种子。宿主保存每个调用的完整返回值，Python 重新读取全部输入并独立计算预期；不依赖 Python assert，因此 `-O` 不会关闭验证。

宿主记录所加载 DLL 的 SHA256，复核时与实际 DLL 匹配。复用项目已有 IAT 堆观察器，先通过实际导入槽分配17 B并释放进行正校准；对固定选择子集和全部 owned 输入观察 HeapAlloc／HeapReAlloc／HeapFree，核对无残留。观察范围是被测模块的 Windows 堆入口，请求字节与 HeapSize 不能当作进程总内存。输出保留清零 flags 及所有请求形状差异，不强制把不同优化级别的分配数视为相同。

探针保存 Sharpest／Rust 布局、实际 DLL、IR、对象文件、Rust 汇编、dumpbin 实际反汇编与 PE 元数据。独立验证同时检查关键布局。没有计时环节，不产生速度改善、比 GC 更快或完整部署体积结论。结果与失败见[本轮专题](../../docs/2026-12-27-接口借用返回契约.md)；原始产物仅存忽略目录。

拥有数组包装对象的父版／候选／Rust O2原生计时由独立的[timing工具](timing/README.md)执行；上述正确性／堆观察入口仍不计时。计时政策、完整结果重放及性能失败的保留方式见该说明。
