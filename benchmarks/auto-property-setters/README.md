# 自动属性 setter 原生探针

主对照为 Rust Box，另设具有相同构造和写入过程的字段版 Sharpest，隔离属性语法的表示和代码成本。覆盖具名／可选构造、标量复合赋值、构造后拥有属性覆盖、泛型与默认构造参数。四导出均为三个 i32 输入／完整 i32 返回，由独立 Python unchecked 整数 oracle 检查。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/auto-property-setters/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/auto-property-setters
py -B -X utf8 benchmarks/auto-property-setters/probe.py verify artifacts/auto-property-setters
py -B -O -X utf8 artifacts/auto-property-setters/source/probe.py verify artifacts/auto-property-setters
```

prepare 保存 O0／O2 的属性 Sharpest、字段 Sharpest、普通 Rust 与独立观察 Rust 共八库，以及实际 DLL／对象／IR／反汇编、命令、工具链和编译器指纹。每套 5,427 组边界／固定种子输入，共 173,672 次内核调用（包括 8 次观察调用）；Rust 另有 32 次实际布局查询。强制核对双 Sharpest 的实际完整布局与 O2 `.text` 相同；导出内核逐条核对实际 PE 字节，包括 dumpbin 的长指令字节续行。

观察 Rust 复用并冻结 [集合删除探针](../list-remove-at/main.rs)的分配器协议；只有观察构建让 Box 指针经过 black_box 来保持物理分配。Sharpest 的 HIR 与四配置原生轨迹由 `AutoPropertySetterTests`／`ArrayResourceTests` 核对；真实实体映射及失败清理由 `CsvEntityMappingTests` 覆盖。观察执行的请求数不能解释为普通 O2 的堆请求数，也不涵盖分配器内部开销或 RSS。

双方使用 x86-64／SSE2 基线并显式关闭更高指令集，记录实际 LLVM 版本。PE／清单辅助逻辑复用并冻结 named-arguments 探针；verify 审计清单并重新执行实际冻结库，普通和 `-O` 均使用显式校验。原始产物仅保存在忽略目录。此探针核对功能、表示与生成代码；吞吐、RSS 与编译速度仍须独立验收。
