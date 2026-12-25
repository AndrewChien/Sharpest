# UTF-16 默认 Int32 转换验证

Sharpest 源码库对齐固定 TinyCsvParser 的默认 Int32Converter。原始转换器通过真实 .NET 10.0.10 执行，Rust 是原生代码与资源的主要对照；C# 另执行同一 `.sp` 库源码。原始接口及范围见 [RFC 0057](../../docs/rfcs/0057-utf16-int32-parsing.md)。

采集使用全新目录：

```powershell
py -X utf8 eng/utf16-int32.py artifacts/my-utf16-int32
```

命令保存完整输入及每个 status/value、两档实际 DLL、IR/汇编、反汇编和堆观察。需要已构建的 Sharpest Release CLI、Rust、MSVC、Windows SDK 和本机 .NET 10.0.10。它不运行完整语言门禁；正式阶段档案额外保存完整 eng/verify.ps1 的输入指纹、TRX、40 示例与源码快照。

输入包含全部 65,536 UTF-16 码元的六种位置、短文法组合、边界邻域、固定种子及长前导零。借用解析适配器不转码，out 结果允许覆盖输入，宿主逐项核对结果与输入未被意外修改。Rust 用独立 u32 checked 累计实现同一默认文法，不调用 .NET。

32 份借用解析观察各带一次 17 B IAT 分配/释放正控制；80 份 Buffer 观察单独记录调用者缓冲区。Sharpest 的零初始化与 Rust 的显式填充可能使用不同 HeapAlloc flags，验证按两侧实际策略分别检查。这里没有运行计时、进程总内存、GC 速度或构建成本结论。

正式冻结档案由仓库根目录的阶段记录链接。只读复核使用：

```powershell
py -X utf8 eng/check-utf16-int32.py benchmarks/results/2026-12-26-utf16-int32-win-x64 --worktree --rerun-native --output artifacts/utf16-int32-replay.json
```

输出应写在冻结目录外。校验器重建完整输入顺序，以独立文法与任意精度整数逐项检查，并核对完整门禁、父轮测试保留、39 份既有示例机器码及源码指纹。`-O` 也应得到相同结论。
