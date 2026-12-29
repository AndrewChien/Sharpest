# class 自动属性原生探针

主对照为 Rust Box，另设具有完全相同构造过程的 readonly 字段版 Sharpest，隔离自动属性语法的表示和代码成本。覆盖具名／可选参数、构造入口分配、构造内拥有属性覆盖、泛型与零实参全可选构造。四个导出采用三个 i32 输入／完整 i32 返回，使用独立 Python unchecked 整数 oracle。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/class-auto-properties/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/class-auto-properties
py -B -X utf8 benchmarks/class-auto-properties/probe.py verify artifacts/class-auto-properties
py -B -O -X utf8 artifacts/class-auto-properties/source/probe.py verify artifacts/class-auto-properties
```

prepare 保存 O0／O2 的自动属性 Sharpest、readonly 字段 Sharpest、普通 Rust 与独立观察 Rust 共八库，以及实际 DLL／对象／IR／反汇编、命令、工具链和编译器指纹。每套 5,427 组边界／固定种子输入，共 173,672 次内核调用（包括 8 次观察调用）；Rust 另有 32 次实际布局查询。比较句柄、负载、对齐与字段偏移，并报告双 Sharpest 实际 `.text` 是否一致。verify 审计清单并重新执行实际冻结库；普通和 `-O` 均使用显式校验。

观察 Rust 复用并冻结 [集合删除探针](../list-remove-at/main.rs)的分配器协议；只有观察构建让 Box 指针经过 black_box 来保持物理分配。Sharpest 的独立 HIR 和四配置原生轨迹由 `ClassAutoPropertyTests`／`ArrayResourceTests` 核对。观察执行的请求数不能解释为普通 O2 的堆请求数，也不涵盖分配器内部开销或 RSS。

双方使用 x86-64／SSE2 基线并显式关闭更高指令集，记录实际 LLVM 版本。PE／清单辅助逻辑复用并冻结 named-arguments 探针。原始产物仅保存在忽略目录。此探针核对功能、表示与生成代码；不测吞吐、RSS、编译速度或正常 O2 分配消除后的堆请求，不能用代码体积代替性能证明。
