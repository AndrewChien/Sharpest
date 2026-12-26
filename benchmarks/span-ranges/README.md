# Span 空视图与范围探针

主对照为 Rust，目标为 Windows x64，基准 CPU x86-64，O0/O2、无 LTO/PGO。它检验静态空来源、函数转发、借用聚合、`s[a..^b]`、`s[^1]` 和原始 CsvRow 普通/去引号/非负缺失字段的输出。C# 宿主直接编译固定的原始 CsvRow/CsvOptions/CsvFieldRange，在所覆盖路径逐输入核对。

探针 `Row` 只包含上述路径，没有原始反转义分支或 GetString；不表示原始公开 API 或整个 TinyCsvParser 迁移完成。Rust 使用等价借用切片、`repr(C)` FieldRange 和 Windows heap 请求观察；双方初始化方式仍有区别：Sharpest 请求清零，Rust 分配后填充。请求量不是完整进程内存。

从仓库根执行：

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -X utf8 eng/span-ranges.py artifacts/span-range-evidence
py -X utf8 eng/check-span-ranges.py artifacts/span-range-evidence
```

目录必须不存在。采集器保存完整有序输入、C# 和 Sharpest/Rust O0/O2 的三项逐输入输出、20 份真实堆观察，以及同次链接 DLL 的 LLVM IR/汇编和实际 DLL 反汇编。检查器独立生成输入及输出 oracle，核对全部输出、运行时、堆字段、DLL 指纹和 Release 导出代码。它不依赖 Python assert，因此 `py -O` 仍执行检查。

本探针不测时间、进程内存或编译成本，不产生完整性能/内存验收结论。`--gate` 和 `--sealed` 用于已附带完整回归、输入快照、父版记录和封存清单的归档。
