# 单值搜索与 Rust 代码对照

探针从当前源码构建 Sharpest／Rust O0、O2 四个实际 DLL。Sharpest 使用 `IndexOf(value)`；Rust 同时提供有界 SSE2 内核及普通 iterator 的 `position`。主对照为 Rust SSE2；不使用 .NET JIT／NativeAOT 作为主要代码质量目标。

```powershell
py -B -X utf8 benchmarks/index-of/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/index-of-probe
py -B -X utf8 benchmarks/index-of/probe.py verify artifacts/index-of-probe
py -B -O -X utf8 artifacts/index-of-probe/source/probe.py verify artifacts/index-of-probe
```

输出目录须为新目录。冻结源码、CLI 依赖指纹、目标／工具链、实际同次 IR／对象／DLL／反汇编和完整返回值摘要；verify 核对全部库存后重新调用实际四库。byte／char 分别覆盖长度0至67、四种偏移、每个首匹配位置、尾部第二匹配、空来源及高位截断，逐次检查来源字节未变。受保护页、全部码元及资源轨迹由编译器测试覆盖。

Windows x64、x86-64 CPU，显式禁用 SSE3／SSSE3／SSE4.1／SSE4.2／AVX／AVX2／BMI1／BMI2；SSE2 基线相同，LLVM 大版本仍可能不同。Sharpest 导出保留既有指针／长度形状检查，Rust unsafe 导出的有效参数由调用方保证；两者只在有效输入域比较。probe 不计时，不据代码大小或指令相似度宣称性能、内存或编译速度达标。过程与二进制留在忽略目录；逐轮观察写入 docs。
