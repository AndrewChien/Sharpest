# Utf16String Rust 主对照

Sharpest 使用 .sp Utf16String，Rust 使用 Box<[u16]>。双方复制外部输入以取得所有权，再执行 FromChars、接管、Clone、消费提取和原数组修改；逐码元观察只读副本、Clone 和修改后的数组，验证独立性。全部码元使用 u16，不转换为 Unicode 标量或 UTF-8。

`utf16_probe` 参数为 UTF-16 指针、i32 码元长度及 i32 selector，返回 i32。selector=-1 查询观察数，-2 与末端索引检查无效选择；每次调用重做整个任务，因此此接口不用于性能计时。源代码构造次数不代表优化后实际堆调用，分配数量另由资源轨迹或 allocator 观察验证。

保存 O0/O2 的实际 DLL、IR、汇编、反汇编和完整输出；同任务的 .NET string 码元与独立 Python 规则作为正确性参考。该批不采集新增计时、进程内存或构建成本，不以函数大小或类型布局宣称整体 Rust 目标完成。见 [实现记录](../../docs/2026-12-26-实例getter与UTF16拥有文本.md)。
