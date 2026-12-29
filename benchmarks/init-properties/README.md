# init 自动属性与 Rust 对照

四个三 i32 输入／完整 i32 返回内核，检查构造具名参数与对象初始化器顺序、拥有属性覆盖、泛型及默认构造参数。Rust 是主对照；等价字段版 Sharpest 用于隔离 init 语法成本。readonly struct、借用聚合、权限、构造完整性与非法后续写入由 `InitPropertyTests` 单独覆盖。

```powershell
dotnet build Sharpest.sln -c Release --no-restore -t:Rebuild
py -B -X utf8 benchmarks/init-properties/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/init-properties
py -B -X utf8 benchmarks/init-properties/probe.py verify artifacts/init-properties
py -B -O -X utf8 artifacts/init-properties/source/probe.py verify artifacts/init-properties
```

prepare 要求新目录，从当前源码生成 O0/O2 的 init 属性 Sharpest、字段 Sharpest、普通 Rust 与独立观察 Rust 共八库。保存准确源码、编译器与工具指纹、实际命令、DLL／对象／IR／反汇编；每套 5,427 组边界／固定种子输入，共 173,672 个完整返回值（包含 8 次观察调用），另查询 32 个实际 Rust 布局值。两版 Sharpest 的完整布局和 O2 `.text` 必须一致；逐条反汇编字节与实际 PE 核对，包括长指令续行，Rust 的分配 shim 保留。

独立观察 Rust 冻结既有 [分配器观察实现](../list-remove-at/main.rs)，使用 black_box 保持观察构建中的物理分配。Sharpest 构造覆盖／清理由 `InitPropertyTests` 和 `ArrayResourceTests` 的 HIR 与四配置原生轨迹检查。观察请求不代表普通优化构建的分配次数，不涵盖 allocator 内部成本或 RSS。

工具沿用并冻结 [具名参数探针](../named-arguments/probe.py)的命令、指纹和 PE 辅助逻辑，双方使用显式 x86-64／SSE2 基线。verify 审计字节并实际重放已冻结 DLL，普通和 `-O` 使用显式校验；后续源码变化后使用该批次自己的 source 校验器。恢复历史批次须先恢复独立归档，普通构建无需历史档案。原始产物仅进入忽略目录；功能、布局和机器码检查不替代吞吐、进程内存及编译速度验收。
