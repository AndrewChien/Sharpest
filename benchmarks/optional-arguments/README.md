# 可选参数与 Rust 原生代码对照

`Optional.sp` 省略默认实参，`Explicit.sp` 在相同声明上显式提供同值实参；`main.rs` 是主对照。四个标量 C ABI 导出覆盖副作用求值顺序、unmanaged 泛型默认值、ref 更新及接口默认值与实现默认值不一致的静态分派。Rust 使用 wrapping 算术对齐现有 Sharpest int 行为。

```powershell
dotnet build Sharpest.sln -c Release
py -B -X utf8 benchmarks/optional-arguments/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/optional-argument-probe
py -B -X utf8 benchmarks/optional-arguments/probe.py verify artifacts/optional-argument-probe
py -B -O -X utf8 artifacts/optional-argument-probe/source/probe.py verify artifacts/optional-argument-probe
```

需要 Windows x64、项目指定 .NET／LLVM、Rust MSVC 工具链和 Visual Studio C++ 工具。输出目录必须全新；不依赖历史产物。复用具名实参探针的 PE、指纹和命令辅助函数，准备时将其复制为 `source/shared.py`，冻结脚本可脱离仓库重放。

O0/O2 各构建 Sharpest 双版本和 Rust，逐次检查边界笛卡尔积及固定种子随机输入的完整 32 位返回值。verify 核对整个冻结清单，再真实加载六库重算所有结果。`require` 检查在 Python 普通／`-O` 下都执行。源码、编译器依赖身份、工具／目标配置、同次 IR、对象、DLL、汇编、导入导出和实际反汇编全部保留；各次 Sharpest 构建前后核对编译器身份。

双方固定 x86-64 CPU 和 SSE2 基线，记录 LLVM 版本差异。O2 双 Sharpest 的整个实际 `.text` 节须相同；Rust 对照需读取真实导出函数，不用包含 CRT 的整节大小推断函数质量。探针不计时、不测进程内存或编译速度；资源轨迹由编译器测试独立覆盖，代码相同不能证明整体目标达成。原始产物仅放忽略目录，批次结论写入 docs。
