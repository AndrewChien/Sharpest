# CSV 字段值 Rust 主对照

Sharpest 与 Rust 同样拥有完整 UTF-16 输入、可复用字段范围和一个由调用者预留的 scratch。普通字段借用输入，转义字段先查长度再写 scratch；Rust 使用 u16 保留孤立代理项，不以 Unicode 标量替代 UTF-16。错误文本的现有编码限制继续保留。

`fields_probe` 是完整观察探针：参数为只读 UTF-16 指针/长度，随后七个 i32（delimiter、quote、escape、skip、comment、capacity、selector），返回一个 i32。每个 selector 都重新执行整个任务，依次观察记录元数据、字段长度/内容、scratch 未写区域和 EOF；它不能用于计时业务 API。外部输入在每次调用中复制一次取得所有权。

参考值直接执行固定原始同步方法与 CsvRow.GetSpan/GetString，并由独立 Python 模型重算；实际 DLL 在 O0/O2 分别逐项核对。保存 DLL 的反汇编、LLVM IR、汇编、导入表和函数 unwind 范围以便对齐 Rust。源码和证据路径见 [本轮记录](../../docs/2026-12-26-CSV字段视图与反转义.md)。

这一批不采集运行耗时、进程内存、allocator 元数据或构建成本，不以正确性、无输出分配或机器码范围宣称整体性能/内存目标完成。编译器及该库仍为 Windows x64 原型，完整第二模块和 E08 继续进行。
