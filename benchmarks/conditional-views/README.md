# 条件 Span：Rust 主对照

本实验检查 [RFC 0039](../../docs/rfcs/0039-conditional-views.md) 的条件视图在实际缓冲区读取、原地修改和嵌套选择中的输出与代码生成。Sharpest 与 Rust 都使用运行时长度的拥有缓冲区，视图不拥有数据。当前入口不计时，不采集进程内存，也不作完整性能或内存验收。

从仓库根目录执行，先构建 CLI，并使用尚不存在的输出目录：

```powershell
dotnet build src/Sharpest.Cli -c Release --no-restore
.\eng\conditional-view-codegen.ps1 -OutputDirectory benchmarks/results/my-conditional-views
py -X utf8 -O eng/verify-conditional-views.py benchmarks/results/my-conditional-views --check-damaged
```

固定 Windows x64、x86-64、Sharpest LLVM 20.1.2、Rust 1.98.1 / LLVM 22.1.8，dev O0、release O2，无 LTO/PGO。Rust 编译同次输出 DLL、LLVM IR 和汇编，再直接反汇编双方实际 DLL。

三个导出均接受 `count,seed` 并返回校验值：

- `read`：按 seed 奇偶选择两个数组之一，读取后四分之三的切片。
- `mutate`：选择可写切片并修改，再读取两个拥有数组的异或校验和。
- `nested`：通过嵌套条件选择三个数组之一，继续 Slice 和读取。

dev/release、双方实现、三个导出、八档 count 和六档 seed 共 576 个输出，由独立 Python 任意精度算法核验。seed 包括 2，确保嵌套条件的中间分支也有独立覆盖。所有指纹、工具链范围、导出及实际反汇编的映像关联均须匹配；`--check-damaged` 额外拒绝十类损坏副本。

源码借用安全、C# 值语义、资源释放及完整回归另由测试套件和专题记录说明。IR 中的 alloca/load/store 数只描述各自导出，Rust 可能保留独立数组构造 helper；不得将计数直接解释为速度或总内存胜负。

## 冻结产物的运行与内存测量

`eng/measure-conditional-view-costs.ps1` 使用 `2026-12-25-conditional-views-win-x64-all-branches` 的原始 DLL、IR 和反汇编，并核对父轮完整回归与当前输入。它只构建测量宿主，拒绝覆盖已有结果目录。

```powershell
.\eng\measure-conditional-view-costs.ps1 -OutputDirectory benchmarks/results/my-conditional-view-costs
py -X utf8 eng/check-conditional-view-costs.py benchmarks/results/my-conditional-view-costs --replay-only
py -X utf8 -O eng/check-conditional-view-costs.py benchmarks/results/my-conditional-view-costs
```

计时协议在采样前固定：三个导出、257/65,536 元素、selector 0/2/7，共十八项；七对独立进程按对交替实现顺序，每项十次预热、十五批样本。短/长项每批调用 8,192/128 次，seed 为 `selector+4*sample`，保持选择分支且改变数据。每批保存全部返回值，计时包含原生调用、缓冲区构造、访问、释放及输出捕获，排除加载、预热、校验和编码。宿主关闭 tiering/PGO，记录全部 DOTNET_/COMPlus_ 覆盖、实际托管分配和各代 GC；这些数据不能解释为 .NET 实现的速度比较。

统计以进程内中位数为单位，对七对进程的对数耗时比做精确 bootstrap。十八个单项和一个几何均值构成十九项家族；上、下界分别作单侧 Bonferroni 校正，有限主机和进程样本不能提供跨环境保证。read/mutate 的 selector 0、2 属于相同选择分支，保留这两个预定输入，不将它们解释为两个不同分支。

堆观察在独立进程通过模块 IAT 观察原 DLL 的 HeapAlloc/HeapFree/HeapReAlloc，覆盖负数、空及四档正长度，保留请求量、HeapSize、flags 和残留块。进程内存另以 1,048,576 元素、seed 2 测三个导出；每项 Empty/Sharpest/Rust 各七进程，共六十三进程，按组轮转顺序。每个进程只运行一个导出、一个实现；保存加载前、加载后、预热后和工作后的工作集、私有提交与进程峰值。峰值包含宿主、映像、allocator 和历史分配，不能用返回后的读数声称实时存活堆或完整内存胜出。没有 GC 速度或编译速度验收。
