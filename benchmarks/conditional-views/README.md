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
