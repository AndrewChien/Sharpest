# 显式所有权 CsvRow 对照

该工具直接使用真实 `modules/TinyCsvParser/CsvRow.sp`，以 Rust 为原生主对照；C# 同时编译迁移源码与固定原始 CsvRow/选项/范围，逐码元比较两条完整字段路径。它没有计时或完整进程内存测量。

```powershell
py -X utf8 eng/csv-row.py benchmarks/results/my-csv-row-run
py -X utf8 eng/check-csv-row.py benchmarks/results/my-csv-row-run
```

使用全新目录；依赖仓库 Release CLI、已安装的 .NET 10.0.10、Rust 和 Windows x64 原生工具链。主机项目依赖锁定还原。保存输入、完整 UTF-16 输出、工具版本、编译日志、实际 O0/O2 DLL、IR/汇编、实际 DLL 反汇编和四十份校准的模块 IAT 堆观察。

受当前 C ABI 限制，probe 以只读输入和整数 selector 逐次返回长度/每个码元，并在内部检查 scratch 尾部。该重复构造工具用于完整值差分，不能当作真实应用调用成本。retained 另以一个完整调用执行反转义/校验和，拥有分支在原始行及范围修改后再读取独立文本；实际堆观察针对 retained，seed 7，输入长度 -1/0/1/17/257，两种输出策略。Rust 可以正常优化两条负载，不人为保留任何一侧可消除的分配。

范围记录采用相同字段声明；堆报告分别保留数组初始化 flags。请求字节与 HeapSize 报告不等于 allocator 元数据、提交页、工作集或完整部署体积。实际导出函数的 PE `.pdata` 范围也不等于完整可达代码或最终可执行文件大小。完整包、语言总体性能、GC 优势和编译成本仍待单独验收。接口见 [RFC 0061](../../docs/rfcs/0061-csv-row-owned-text.md)。
