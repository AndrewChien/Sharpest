# 内联输出的 Rust 主对照

五个任务覆盖推断声明、显式声明、Copy 丢弃、拥有输出及拥有丢弃。Sharpest 每项另有预先声明局部的语法控制；Rust 使用值返回及 Box 构造／释放，作为生成代码和资源成本的主对照。拥有工厂两侧分别保持 NoInlining／inline(never)，防止把分配任务直接折叠为标量。

```powershell
dotnet build src/Sharpest.Cli -c Release
py -B -X utf8 benchmarks/output-declarations/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/output-declarations-new
py -B -X utf8 benchmarks/output-declarations/study.py verify artifacts/output-declarations-new
py -O -B -X utf8 benchmarks/output-declarations/study.py verify artifacts/output-declarations-new
```

需要 Windows x64、MSVC dumpbin、本机 rustc、.NET SDK 与10.0.10运行时。准备入口要求新目录，记录实际工具链和 CLI 指纹。Sharpest 使用默认 Dev／Release；Rust opt-level=0／2、panic=abort、单 codegen-unit、target-cpu=x86-64，不启用 LTO／PGO。

输入复用实例泛型探针的独立矩阵：11个 int 边界值组合、固定随机种子的2,048个三元组以及完整65,536个16位码元。宿主把每次完整 int32 返回值写出；Python 独立生成预期，完整比较并再次逐值调用原生库。不是仅比摘要。

每库先经目标模块实际 IAT 分配／释放17 B作正校准，再观察固定输入子集。前三项及各自控制应零请求；两个拥有任务及其控制各申请4 B并全部释放。记录请求标志、峰值、次数和剩余块；Sharpest class 为 flags8，Rust Box 为 flags0。观察限目标模块 HeapAlloc／HeapFree，不包括完整分配器元数据及进程总内存。

保存实际 DLL、对象、IR、反汇编及 PE 信息。O2 语法控制同时比较对象代码与重定位目标；只允许末尾 ret 之后的规范 NOP 对齐差异。Rust 比较保留各任务原始区间与字节前缀结果，不把拥有调用路径差异隐藏为相等，也不按符号长度推导速度。对象区间可能含对齐填充，必须结合反汇编理解。

本探针不计时，不新增全语言性能、GC竞争、进程内存或编译速度结论。阶段结果与失败见 [专题记录](../../docs/2026-12-27-内联输出声明.md)；原始二进制、日志和返回值只在忽略目录保存。常规复现不依赖历史归档。
