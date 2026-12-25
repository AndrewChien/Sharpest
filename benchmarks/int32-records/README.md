# 调用者缓冲区中的 UTF-8 Int32 记录

Sharpest 普通源码库及 Rust 标准库对照接收相同的真实 C ABI `pointer, int32 byte_length, int32 part`。输入由宿主显式固定，正长度区域在调用期间保持可读且无并发写入。双方只读解析，不复制或取得输入所有权。文法和边界见 [RFC 0041](../../docs/rfcs/0041-readonly-buffer-exports.md)。

探针保存每次输入及四个结果字段：success、sum、count、errorOffset；每个字段通过独立调用获得。二进制记录为小端 Int32 输入长度、对应原始字节及四个小端有符号 Int32。它覆盖 UTF-8 标签、LF/CRLF、失败行、累计溢出、所有单字节标签/值、确定性生成多行输入、变异输入及长标签/前导零。

从仓库根目录执行，收集入口要求不存在的新目录：

```powershell
py -X utf8 eng/int32-records.py artifacts/record-evidence
py -X utf8 eng/verify-int32-records.py artifacts/record-evidence --worktree --damage-checks
```

固定 Windows x64、Rust 1.98.1 / LLVM 22.1.8、Sharpest LLVM 20.1.2、x86-64、O0/O2、无 LTO/PGO。实际 .NET 文件宿主另对四种原生配置运行 sample、empty、invalid 和 overflow 文件。C# 参考适配器把外部指针复制到 byte 数组后运行相同 `.sp` 库，只用于结果核验；该复制不能用于衡量原生 ABI 的零拷贝成本。

本入口不计时、不测完整进程内存；生成代码、IR 与导入检查仅证明本产物的调用路径和依赖范围。冻结工程门禁、旧整数 ABI 对照与证据清单随专题档案保存。此示例是可运行的 .NET 原生模块采用路径，不是外部真实项目迁移完成证据。

宿主另以独立进程运行保护页探针：把原始输入放在只读页面，两侧禁止访问，分别靠左/靠右放置有效记录和非法尾字节。它检查四种原生配置，验证只读访问和边界；保留逐案例长度、位置、输入摘要及结果。
