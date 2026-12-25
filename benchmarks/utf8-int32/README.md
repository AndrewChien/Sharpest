# UTF-8 / ASCII Int32 解析核验

这是严格整段十进制解析的正确性和分配核验，Rust 标准库是主对照。没有运行时间结论。库接口及范围见 [RFC 0040](../../docs/rfcs/0040-utf8-int32-parsing.md)。

`Kernels.sp` 显式链接 `lib/Sharpest.Text/Utf8Parser.sp`，同一源码也交给 C# 宿主。Rust 使用 `str::from_utf8` 和 `str::parse::<i32>()`。

- `Packed` 用六个 Int32 C ABI 参数传递至多十六个字节、长度和结果选择，分别返回成功状态与输出值。Sharpest 构造的数组和 Rust 栈数组有不同存储成本，此适配器只核验结果。
- `Zeros` 用运行时长度构造一个字节缓冲区，测试长前导零、尾部非法字节、正负末位数字及短边界。原生 HeapAlloc/HeapFree 观察核对调用者缓冲区和解析后的资源平衡。
- `Probe.cs` 保存每个输入及两个结果字段，覆盖所有零至二字节组合和确定性生成输入；失败输出也必须为零。固定记录长度为二十五字节：一字节长度、十六字节补零输入、两个四字节小端有符号 Int32。

构建 Sharpest Release 宿主后，从仓库根目录运行：

```powershell
py -X utf8 eng/utf8-int32.py artifacts/utf8-int32-evidence
py -X utf8 eng/verify-utf8-int32.py artifacts/utf8-int32-evidence --damage-checks
```

收集入口要求新目录、Rust 1.98.1 / LLVM 22.1.8、Windows x64 的现有链接环境。Sharpest 使用 LLVM 20.1.2，分别构建 dev/O0 和 release/O2；禁用 LTO/PGO。宿主仅用于记录和堆调用观察，其 .NET 运行依赖不属于 Sharpest DLL 的运行依赖。

完整工程门禁和冻结源码另随阶段档案保存。以档案中的专题文档和验证结果为准，不把本探针当作真实项目迁移完成或全语言性能达标。
