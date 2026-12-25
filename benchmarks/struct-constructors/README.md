# struct 构造、只读成员与 Rust 产物

本探针核对普通 struct 的显式构造、readonly 字段/struct、仅有 get 的自动属性、readonly 实例方法与拥有缓冲区。Rust 是原生正确性、实际生成代码和实际堆请求的主对照；同源码 C# 作为额外语义对照。它不提供新计时、进程总内存、GC 速度或编译速度结论，也不表示 ref struct/CsvRow 已迁移。

```powershell
# 使用全新输出目录，不覆盖已有证据
py -X utf8 eng/struct-constructors.py artifacts/my-constructor-run
py -X utf8 eng/check-struct-constructors.py artifacts/my-constructor-run

# 只读核对已冻结批次，包含本轮完整门禁
py -X utf8 eng/check-struct-constructors.py benchmarks/results/2026-12-26-struct-constructors-win-x64 --gate --sealed
```

先按根使用指南构建 Release 编译器，并安装固定 Rust 工具链、MSVC 和 Windows SDK。探针宿主锁定 .NET 10.0.10，禁止运行库滚动。dev/release 对应 Sharpest O0/O2 与 Rust opt-level=0/2；目标均为 Windows x64/x86-64，禁用 LTO/PGO。Rust 和 Sharpest 的 LLVM 版本不同，保留工具版本及原始命令，不声称优化预算严格相同。

Kernels.sp 同时由 Sharpest 和 C# 编译。retained 导出构造包含三个数字的 Position 并读取 Sum；stamp 区分显式无参构造和 default；evolve 在构造体中执行整数递推，读取只读属性。每端完整保存边界组合、完整 16 位域衍生值与确定性随机输入的全部输出，由独立 Python 重新生成顺序并核对 32 位回绕运算。

buffer 另行验证拥有型构造：先构造并填满可写数组局部，再转交 readonly 字段，最后求和并释放。IAT 观察器读取实际 HeapAlloc/HeapFree 请求，正长度 buffer 是同 DLL 的正控制；retained 是无额外分配的标量路径。Sharpest 数组使用 flags=8 的清零分配再填充，Rust 使用 flags=0 后完整填充，差异保留在直方图中。请求字节与进程内存、allocator 内部瞬时占用分开计量。

实际 DLL、PE 元数据与 DLL 反汇编和本次链接同时生成的 IR/汇编一并保留。代码大小或局部相同指令不代替运行时间验收。完整说明见 [构造与只读成员验证](../../docs/2026-12-26-结构体构造与只读成员.md)。
