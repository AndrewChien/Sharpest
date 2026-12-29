# 声明初值与 Rust 对照

四个三 i32 输入／完整 i32 返回内核，覆盖声明初值、具名构造实参、拥有成员连续覆盖、泛型与无显式构造的 class。Rust 是主对照；显式构造字段版 Sharpest 用于隔离声明初值的表示成本。结构体零值、借用聚合与非法声明作用域由 `MemberInitializerTests` 单独覆盖。

```powershell
dotnet build Sharpest.sln -c Release --no-restore -t:Rebuild
py -B -X utf8 benchmarks/member-initializers/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/member-initializers
py -B -X utf8 benchmarks/member-initializers/probe.py verify artifacts/member-initializers
py -B -O -X utf8 artifacts/member-initializers/source/probe.py verify artifacts/member-initializers
```

prepare 要求新目录，从当前源码生成 O0/O2 的声明初值 Sharpest、显式构造 Sharpest、普通 Rust 与独立观察 Rust 共八库。保存准确源码、编译器／工具指纹、实际命令、DLL／对象／IR／反汇编；每套 5,427 组边界／固定种子输入，共 173,672 个完整返回值（包含 8 次观察调用），另查询 32 个实际 Rust 布局值。两版 Sharpest 的完整布局和 O2 `.text` 必须一致；逐导出指令核对 PE 实际字节，包括长指令续行，Rust 的分配 shim 保留。

独立观察 Rust 冻结既有 [分配器观察实现](../list-remove-at/main.rs)，用 black_box 保持观察构建中的物理分配。拥有内核保留声明初值产生的中间 Leaf，不能因后来覆盖便省略观察。Sharpest 的实际构造／覆盖／清理由 `MemberInitializerTests` 和 `ArrayResourceTests` 的四配置原生轨迹检查。观察请求不代表普通优化构建的分配次数、allocator 内部成本或 RSS。

工具沿用并冻结 [具名参数探针](../named-arguments/probe.py)的命令、指纹和 PE 辅助逻辑，双方使用显式 x86-64／SSE2 基线。verify 审计字节并实际重放已冻结 DLL，普通和 `-O` 使用显式校验；后续源码变化后使用该批次自己的 source 校验器。恢复历史批次须先恢复独立归档，普通构建无需历史档案。原始产物仅进入忽略目录；功能、布局和机器码检查不替代吞吐、进程内存及编译速度验收。
