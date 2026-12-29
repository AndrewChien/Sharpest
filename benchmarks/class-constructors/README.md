# class 构造原生探针

主对照为 Rust Box，另设等价 Sharpest 对象初始化器版本，覆盖具名／可选参数、构造入口分配、拥有字段覆盖、泛型与零实参全可选构造。四个导出采用三个 i32 输入／完整 i32 返回，使用独立 Python unchecked 整数 oracle。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/class-constructors/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/class-constructors
py -B -X utf8 benchmarks/class-constructors/probe.py verify artifacts/class-constructors
py -B -O -X utf8 artifacts/class-constructors/source/probe.py verify artifacts/class-constructors
```

prepare 保存 O0/O2 的两种 Sharpest、普通 Rust 与独立观察 Rust 库，实际 DLL／对象／IR／反汇编、命令、工具链和编译器指纹。每套 5,427 组边界／固定种子输入，共 173,672 次内核调用（包括 8 次观察调用）；Rust 另有 32 次实际布局查询。比较句柄、负载、对齐与字段偏移，并报告双 Sharpest 实际 `.text` 是否一致。代码体积不作为性能证明。

观察 Rust 通过现有 [集合删除探针](../list-remove-at/main.rs)的分配器协议计数；prepare 冻结完整来源及提取后的模块。只有观察构建让 Box 指针经过 black_box 来阻止分配消除，不能将其分配数解释为普通 O2 的请求数。Sharpest 的独立 HIR 和四配置原生轨迹由 `ClassConstructorTests`／`ArrayResourceTests` 核对；这些也属于观察执行。

双方使用 x86-64／SSE2 基线并显式关闭更高指令集，记录实际 LLVM 版本。复用并冻结 named-arguments 的 PE／清单辅助逻辑；verify 审计清单并重新执行实际冻结库，普通和 `-O` 都执行显式校验。原始产物仅保存在忽略目录。本探针不测吞吐、RSS、编译速度或正常 O2 分配消除后的堆请求。
