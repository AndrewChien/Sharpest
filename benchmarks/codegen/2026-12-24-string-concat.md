# 2026-12-24：UTF-8 字符串二元拼接与 Rust 主对照

本轮接通 `string + string` 的源码、HIR、借用检查、LIR、参考执行和 Windows x64 原生路径。Rust 始终是主要对照；C# BCL 和 Python Unicode codec 仅作独立正确性 oracle。本批不包含计时或总进程内存验收。

## 行为与实现

输入按从左到右的顺序只求值一次，分别建立共享只读借用；在复制结束前，右侧不能消费或替换左侧来源。结果独立拥有，操作完成后两侧仍可使用。支持 `a+a`、字段/集合元素、in 参数、借用返回、临时值、嵌套连接和 `a=a+b`。借用字节视图可以与拼接并存，覆盖源仍受视图最后使用约束。

总长度用 i64 求和并检查 int.MaxValue 后再分配；非空结果只分配一次，容量等于总长度，使用未初始化缓冲区和两段 memcpy，无新增 UTF-8 校验。双空输入不分配；单空输入构造独立副本。链式连接尚未融合，字面量拼接尚未常量折叠，`+=` 提供 SHP3024 诊断。完整契约见 RFC 0033。

普通拼接和追加存在不同复用机会：本批 Rust 用 `[a.as_str(),b.as_str()].concat()` 保留原始输入，不能用消费左侧的 `String + &str` 冒充同语义结果。

## 正确性与资源

新增 25 个共用程序，在 HIR 与原生 O0/O2 中验证内容、移动后状态、覆盖、视图和副作用次序；9 项操作/所有权负例、2 项视图逃逸检查以及 O0/O2 的长度溢出和分配失败终止检查通过。溢出测试使用合成长句柄，并让意外分配产生不同退出码，保证并非靠巨型分配失败代替溢出检查。

9 条手写轨迹并入真实堆观察，在 O0/O2、真实/强制搬迁分配器四种组合通过。未初始化缓冲区使用 0xA5 填充，观察结果与独立 HIR 资源模型比较；新增 memcpy 调用要求观察测试的手动链接路径也带上同版 MSVC 内存库，生产 EXE/DLL 链接路径已有此支持。

ConcatKernels.sp / concat.rs 覆盖一般拼接、自身拼接、单空拼接和两次连接。每侧对 0–129、191/192/193、255/256/257、511/512/513、1024、4096 共 141 种规模和 4 种数据变体检查 2,256 个输出，合计 4,512 个输出；原生 O0/O2 测试也各独立核对 2,256 个。输入包括 ASCII、NUL 和有效四字节 Unicode，oracle 通过 Unicode 标量构造文本并使用 BCL/Python 编码，不复用原生字节填充器。

128 份 IAT 堆观察覆盖两侧实现、四个内核、0/1/257/65,536 四种规模与四种数据变体。全部分配、最终释放、请求字节、峰值存活请求字节和分配 flags 符合独立预期，无 realloc 或残留块。例如 count=65,536、kind=0 的一般拼接，两侧各分配 65,536 B 和 131,072 B 输入、196,608 B 结果，共三次分配/释放，峰值请求量和 HeapSize 报告合计均为 393,216 B；结果用 flags 0，输入用 flags 8。

这些是请求 payload 和当前 Windows heap 返回的块大小，不包含 allocator 元数据、提交页、调用栈、进程工作集或发布依赖闭包。四个内核刻意继续读取原始输入，防止把消费或优化消除当成借用拼接的成本。

## 实际机器码

固定 x86_64-pc-windows-msvc、x86-64 通用 CPU、Sharpest LLVM 20.1.2 default<O2> 与 Rust 1.98.1 opt-level=2、panic=abort。双方 LLVM 版本和优化成本模型仍不同。IR、Rust 汇编及反汇编来自这次实际链接的 DLL。

| 导出 | Sharpest 实际函数范围 | Rust 实际函数范围 |
| --- | ---: | ---: |
| concat | 739 B | 885 B |
| self_concat | 619 B | 891 B |
| empty | 479 B | 592 B |
| chain | 466 B | 712 B |

表中为 PE .pdata 定义的导出所在函数范围，包含内联的观测散列，不包含被调用 helper；不是可独立比较的纯拼接指令数。一般拼接两侧实际保留一次结果分配和两次 memcpy。Sharpest 的 Make 位于 RVA 0x10B0，未初始化分配器位于 0x1070，memcpy 位于 0x1C90；concat 位于 0x1340，两次复制分别在 0x13AA/0x13B9 调用 0x1C90。Rust concat 位于 0x1720，0x179D 调用 Rust 分配 shim，0x17BC/0x17CB 调用其链接的 memcpy。结果构造没有再进入 UTF-8 验证器，输入构造仍有各自的验证。

Sharpest 单空路径优化为一次有效 memcpy；连接链的静态前后缀使用直接存储，保留两次分配和动态部分复制。Sharpest 优化 IR 的散列主循环展开四次，Rust 展开八次；这些代码生成差别需后续计时评估。Sharpest 在连接链完整表达式结束时释放中间缓冲区，Rust 命名中间值在作用域清理，其峰值分配仍相同。

本 DLL 的 .text 为 Sharpest 4,877 B、Rust 85,416 B；文件为 8,704 B / 119,808 B。Sharpest 仅导入 KERNEL32，Rust 另有标准库/CRT 依赖。两侧运行库和链接闭包不同，文件或导出大小较小不构成速度、完整部署体积或完整内存的胜出证明。

## 验证与重放

执行完整 eng/verify.ps1，Release 构建零警告、零错误，5,475 项测试全部通过，零失败、零跳过，26 个原生示例通过。拼接与资源专项 96 项此前另行通过。25 个未修改的示例与父归档的 .text 逐字节及导入库列表相同；strings 示例新增拼接行为，保留前后字节指纹。

离线验证器检查保存文件的 SHA-256、完整文件集、逐项输出、覆盖范围、分配直方图、无残留块、实际 PE 范围与代码生成 DLL 身份；`--worktree` 额外核对当前实现源码。17 种重新计算指纹后的语义损坏在 Python 普通和 -O 下均被拒绝。全部检查使用显式异常，不依赖 assert。

~~~powershell
./eng/verify.ps1
./eng/string-concat.ps1 -OutputDirectory artifacts/new-string-concat
py -X utf8 eng/test-string-concat-evidence.py artifacts/new-string-concat
py -O -X utf8 eng/test-string-concat-evidence.py artifacts/new-string-concat
py -X utf8 benchmarks/results/2026-12-24-string-concat-win-x64/verify.py benchmarks/results/2026-12-24-string-concat-win-x64 --worktree G:/Sharpest
~~~

本轮未宣称比 Rust 或 GC 实现更快。后续需实现有容量复用语义的追加/构建路径，开展预先固定的配对时序，再接入实际文本迁移模块。E06 和完整语言的性能、内存及编译时间目标继续进行。
