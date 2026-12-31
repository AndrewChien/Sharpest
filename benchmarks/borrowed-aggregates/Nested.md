# 嵌套借用聚合与 Rust 对照

NestedKernels.sp 的 Part 保存只读整数视图和 Bias，Pair 内嵌两个 Part 及 Tag，Envelope 再内嵌 Pair。禁止内联的 Pick 接收 Envelope 并返回选中的 Part，导出 Read 根据运行时 key／index读取结果。原创 nested.rs 使用 repr(C) 的相同字段结构及借用寿命；两侧索引非法均返回-1，完整结果含 Bias 和 Tag。

在仓库根目录运行：

```powershell
./benchmarks/borrowed-aggregates/Compare-NestedCodegen.ps1
```

需要项目指定 .NET／LLVM、Rust MSVC 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、Sharpest 库及 Rust 对象／库，NestedProbe.cs 对每个库核对5种key与8种index的40组完整int32结果，包含正负边界，不计时。实际IR、COFF、DLL与头／重定位／符号／反汇编留在忽略的artifacts/nested-aggregates，不依赖历史批次。

2026-12-31本机使用LLVM20.1.2与rustc1.98.1，Sharpest release profile，Rust opt-level=2／panic=abort／target-cpu=x86-64。布局测试和Rust编译期断言均确认Part为24字节，Pair和Envelope为56字节；这是对象存储布局，不承诺内部调用采用同一ABI。Sharpest视图长度是i32，Rust切片长度是usize。

| 实际对象函数 | Sharpest字节 | Rust字节 | 观察 |
| --- | ---: | ---: | --- |
| Pick | 26 | 29 | Sharpest分解输入并经寄存器返回指针／长度／Bias；Rust按地址接收内嵌聚合，复制选中24字节到返回槽 |
| Read | 108 | 135 | 两侧各保留一次直接call；栈参数／返回槽与索引检查序列不同 |
| .text合计 | 134 | 164 | 不包含最终链接／运行库组成，不代表正常路径速度 |

两侧各有两个16字节只读表，表内容一致；都没有为嵌套结构生成堆分配或借用元数据。Sharpest调用方保存rsi并预留0x40字节，Rust保存rsi并预留0x70字节，不能将这一个函数的栈预留外推为完整进程峰值内存。分支序列、长度位宽、函数对齐和Rust展开元数据也不同，不声称指令或完整产物相同，不从代码长度推断运行更快。

本探针没有吞吐、峰值内存、GC或编译速度结论。契约见 [RFC 0151](../../docs/rfcs/0151-nested-readonly-borrowed-aggregates.md)，实际批次与失败修正记录在[进度](../../docs/进度.md)。
