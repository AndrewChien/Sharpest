# 泛型类型的 Rust 对照

Pair／Slot 使用实际用户泛型类型、构造和实例方法；Sharpest 与 Rust 分别编译 O0/O2 DLL，使用相同整数 C ABI。每份 DLL 按独立期望值检查11个整数边界值的两两组合、完整65,536个码元值和10,000对固定种子整数，每组5次返回，共378,285输出；四份实现共1,513,140输出。摘要按有序小端int32计算。

```powershell
& eng/check-generic-types.ps1 -OutputDirectory artifacts/generic-types-new
py -X utf8 eng/check-build-timings.py artifacts/generic-types-new/sharpest-o0.json artifacts/generic-types-new/sharpest-o2.json
```

入口要求全新目录，依赖本机 .NET 10.0.10、Rust 和既有 Windows x64 工具链。Rust 使用 opt-level0／2、单codegen-unit、panic=abort、target-cpu=x86-64，无LTO／PGO；保存实际工具版本。Sharpest 使用既有 Dev／Release。NoInlining／inline(never) 只作用于替换函数。

独立布局输入通过 CLI 输出 Sharpest 的实际字段布局，Rust 二进制使用 size_of／align_of／offset_of 输出对应布局。Pair 的 Rust 参考显式使用 repr(C) 来固定字段顺序，Slot 只有一个字段；这不是任意 repr(Rust) 类型布局等价的保证。

产物、IR、Rust汇编、报告、布局与输出摘要保存在忽略目录。该入口检查正确性和静态布局，不计时，不测进程总内存，也不以小函数的化简代替整体性能验收。方法、失败和实际反汇编观察见 docs 专题记录。
