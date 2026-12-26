# 配置 Ordinal 布尔转换对照

Rust 是原生生成代码、运行成本和内存行为的主对照；固定 TinyCsvParser BoolConverter／NullableBoolConverter 配置 `StringComparison.Ordinal` 作为语义 oracle，另运行 C# 同源版本。

```powershell
dotnet build Sharpest.sln -c Release
py -X utf8 eng/csv-ordinal-tokens.py artifacts/ordinal-token-evidence
py -X utf8 eng/check-csv-ordinal-tokens.py artifacts/ordinal-token-evidence --worktree --output artifacts/ordinal-token-summary.json
```

需要 Windows x64、项目固定 .NET 10.0.10 和 Rust MSVC 工具链。新输出目录必须不存在；Dev／Release 为 O0／O2，CPU x86-64，不开 LTO／PGO。采集入口保存六实现逐输入完整 UTF-16／结果记录、实际 DLL／IR／汇编／反汇编、配置布局和堆观察；不测耗时或进程总内存。原始输出必须存放在忽略目录或独立归档。

`Probe.cs` 动态传入输入和两个 token。覆盖空／相同／空白 token、NUL、大小写、组合字符、代理码元及长公共前缀；全部65,536码元分别作为真、假、同值、不同值、空配置的组成，再覆盖 `Yes`／`No` 五个字符位置的完整替换。Python校验器独立使用逐码元元组相等及Unicode类别判断，检查完整顺序和覆盖；不调用被测库复算。

外部导出为 `convert(data,len,truth,trueLen,falsehood,falseLen,mode,out value)`。mode0是bool，成功status1，value0／1；mode1是bool?，成功null为status1/value0，有值为status2/value0或1。失败status0/value0，未知mode为-1/value0。输出可覆盖任一输入或token，因为所有读取完成后才复制到外部地址。共享输入区域的寿命／有效性由调用者负责，此编码不是可空值／借用配置的稳定ABI。

`buffer(length,mode)`单独构造全空白char[]，用于校准HeapAlloc／Free观察；它不是借用转换本身。`parseheap` 在独立34 B正控制后观察借用转换。`metadata`读取Rust实际配置布局。Host的 `time <native.dll> <label> <rounds>` 对固定十一项输出原始Stopwatch样本，每次检查返回状态和复制输出，包含FFI及宿主开销，排除加载／准备／预热。正式成本采样应在完整回归后交错运行独立进程，记录分层编译设置及全部慢项；不能以最快单样本验收。

契约见 [RFC 0066](../../docs/rfcs/0066-ordinal-bool-tokens.md)，完整CSV用法见[示例](../../examples/csv-ordinal-tokens/README.md)。Unicode忽略大小写、区域比较、原始泛型类API及完整包继续实现。
