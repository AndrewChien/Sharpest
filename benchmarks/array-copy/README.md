# 数组与 List 独立复制对照

本探针对照 Sharpest 数组范围复制、List.ToArray、数组从末尾索引，与 Rust 的拥有切片复制、Vec 有效前缀复制和反向索引。另保留 Sharpest 的显式 Span.ToArray／CollectionsMarshal.AsSpan 和普通索引控制。源和副本都参与结果，分别修改，完整返回值由独立整数模型检查。

Windows x64，在仓库要求的 .NET／LLVM／Rust／MSVC 工具链下运行：

```powershell
dotnet build src/Sharpest.Cli -c Release
py -B -X utf8 benchmarks/array-copy/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/array-copy-run
py -B -X utf8 benchmarks/array-copy/study.py verify artifacts/array-copy-run
py -B -O -X utf8 benchmarks/array-copy/study.py verify artifacts/array-copy-run
```

prepare 需要一个不存在的目标目录，独立构建观察宿主并保存实际编译器、源码、输入、版本、命令、O0／O2 DLL／对象／IR／汇编、反汇编、堆观察和指纹。不依赖历史批次。生成内容全部位于忽略目录，不提交 Git。

每库逐项记录并重新执行 340 组长度／seed 输入。堆观察通过模块 IAT 记录 HeapAlloc／HeapFree，先做真实 17 B 正控制，再核对完整值、申请次数、总／峰值请求、flags、零剩余和无重分配。Rust 源数组的零初始化请求与 Sharpest 完整写入循环的未初始化请求差异显式保留；List 容量固定为 length+7，仅复制有效前缀。

本探针不计时，不测进程总内存或编译速度。COFF 区间包含尾部对齐，O0 导出可能只是跳板；区间长度和字节是否相同不能直接推导性能。Rust 与 Sharpest 使用不同 LLVM 版本，实际差异及结果边界记录在 docs 专题中。
