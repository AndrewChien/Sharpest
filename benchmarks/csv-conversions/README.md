# 默认 CSV 字段转换对照

比较 `Utf16Parser.TryParseBoolean`、`TryParseNullableBoolean`、`TryParseNullableInt32` 和固定原始 TinyCsvParser 默认转换器。Rust 是原生生成代码、运行成本和内存行为的主对照；C# 同源版本及原始转换器用于语义验证。

```powershell
dotnet build Sharpest.sln -c Release
py -X utf8 eng/csv-conversions.py artifacts/csv-conversion-evidence
py -X utf8 eng/check-csv-conversions.py artifacts/csv-conversion-evidence --worktree --output artifacts/csv-conversion-summary.json
```

需 Windows x64、项目固定 .NET 10.0.10 运行时及 Rust MSVC 工具链。输出目录必须不存在；默认目标 x86-64，Dev／Release 分别 O0／O2，不启用 LTO／PGO。脚本收集真实 DLL、LLVM IR、汇编、反汇编、逐输入记录和校准的 Windows heap 观察，**此入口不测耗时**。原始结果留在忽略目录或独立归档中。

`Probe.cs` 重用既有 UTF-16 Int32 语料，并将全部 65,536 码元分别放入 true／false 的九个字符位置；同时覆盖全部大小写组合、空白、NUL、代理项、整数边界与长输入。三个模式分别调用原始默认转换器比较完整结果。Python 校验器独立按 Unicode 类别、显式整数文法和任意精度整数复算；检查实际原始记录、顺序及码元覆盖。

`convert(ptr,length,mode,out value)` 的 mode 0 为 bool，成功状态 1，输出 0／1；mode 1／2 为 bool?／int?，成功 null 状态 1，成功有值状态 2。失败状态 0，输出零；未知 mode 状态 -1，输出零。输入和复制输出可以重叠，长度及指针对齐检查沿用外部包装契约。它不是可空值的稳定 ABI。

`buffer(length,mode)` 单独构造空白 char[] 作为分配正控制。借用转换的观察要求正控制实际捕获到分配／释放，再记录转换路径的 allocator 调用。请求字节、allocator extent 与进程总内存分别解释；该实验不测完整进程内存。

Host 还支持 `time <native.dll> <label> <rounds>`：对固定十一项任务输出原始 Stopwatch 样本，每次调用检查状态及复制输出。它包含 FFI、宿主循环和检查开销，排除加载／输入准备／预热。自行采样时应在完整回归结束后交错运行独立进程，记录宿主分层编译设置并完整保留慢项，不能以单次或最快样本验收。

接口语义见 [RFC 0065](../../docs/rfcs/0065-default-csv-conversions.md)，CSV 实际调用见[字段转换示例](../../examples/csv-conversions/README.md)。配置转换器、泛型映射和完整包继续实现。
