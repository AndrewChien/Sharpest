# 泛型记录的 Rust 主对照

比较泛型只读位置记录与 Rust 泛型 struct 的标量选择、交换、byte／UTF-16 码元截断、结构相等、同算术哈希、拥有对象选择和双缓冲区处理。普通拥有记录的缓冲区任务作为控制。双方统一 C ABI，拥有选择跨越 `[NoInlining]`／`#[inline(never)]` 边界，保留实际资源生命周期。

```powershell
dotnet build src/Sharpest.Cli -c Release
py -X utf8 benchmarks/generic-records/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/generic-records-new
py -X utf8 benchmarks/generic-records/study.py verify artifacts/generic-records-new
py -O -X utf8 benchmarks/generic-records/study.py verify artifacts/generic-records-new
```

需要 Windows x64、Visual Studio C++ 工具、本机 rustc、.NET SDK 及10.0.10运行时。准备命令要求全新目录，保存输入、源码、实际编译器指纹、完整工具链版本、IR、COFF、DLL、反汇编和观察报告。Sharpest 使用默认 Dev／Release 后端，Rust 使用 opt-level=0／2、单 codegen-unit、panic=abort、target-cpu=x86-64，无 LTO／PGO。禁止通过环境变量悄悄改变 Sharpest CPU／优化管线。

复用 `instance-generic-methods` 的输入矩阵、原生调用宿主和 IAT 观察器。每份库记录271,860个实际 int32 返回值；Python独立重建预期字节，并重新调用含相等／哈希的六个标量导出及两个缓冲区导出，核对407,754个新返回值。两语言的 O0／O2 共四份库，分别合计1,087,440个记录值及1,631,016个新返回值。

每库201份堆记录包含一次实际导入槽的17 B分配／释放正校准、128个标量／拥有调用及72个缓冲区调用。标量记录零请求；拥有对象选择同时保有两个4 B对象；非空双缓冲区累计及峰值请求均为4×length B，空缓冲区零请求，全部释放。当前 Sharpest Leaf 请求 flags=8，Rust 为0；填充缓冲区 Sharpest 请求 flags=0，Rust 为8。校验保留这些差异，仅核对目标模块 HeapAlloc／HeapFree 请求，不包含完整分配器元数据或进程总内存。

八种实际布局与 Rust `repr(C)` 比较大小、对齐和字段偏移。Rust char 控制使用 u16，数组使用 Box<[u16]>。Rust 哈希显式采用同一整数算术，不比较标准 Hash。报告从真实 COFF 计算导出符号区间并比较五个 O2 标量函数的 Rust 字节前缀及普通／泛型缓冲区字节；区间可含尾部对齐，Dev 导出也可能是跳板，须结合保留的反汇编解释。

本探针不计时，也不将 .NET 宿主当作目标速度基线。布局、请求字节或部分机器码相同不等于总体性能、完整内存或编译速度达标。阶段数字与失败见[验证记录](../../docs/2026-12-27-泛型记录.md)；原始结果只留于忽略目录。
