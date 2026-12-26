# 接口约束与 Rust trait 主对照

此探针让实际 TinyCsvParser.Native 字段转换经静态泛型接口调用，再与等义 Rust trait 具体化实现对照。固定 C ABI `convert(data,length,mode,output)` 使用 UTF-16 输入，mode 0／1／2 分别为 bool／bool?／int?；`buffer` 为显式拥有输入的分配正控制。

在仓库要求的 Windows x64、.NET 和 Rust 工具链环境运行：

```powershell
& eng/check-interface-constraints.ps1 -OutputDirectory artifacts/interface-constraints-new
```

输出目录必须不存在，入口拒绝覆盖历史证据。命令从当前源码构建 CLI 与宿主，以锁文件还原宿主依赖，保存原始转换器、同源 C# 泛型接口、Sharpest Dev／Release 和 Rust O0／O2 六份完整压缩记录及摘要。复用 CsvConversionProbe 的完整 UTF-16 码元、布尔位置替换、整数边界、空白和尾 NUL 输入与外部输出别名检查。原始上游源码与许可证继续使用测试目录中的固定副本。

Rust 使用 edition2024、panic=abort、单 codegen-unit、target-cpu=x86-64，无 LTO／PGO；工具链版本由入口实际记录。Sharpest 额外保存布局、原始／优化后 IR 和可校验的 `--timings` 报告，Rust 保存对象、IR 和汇编及独立布局程序。入口没有执行正式计时、进程总内存或构建提速比较；报告中的构建时间只是相应一次诊断。

接口方法为只读接收者，具体化后调用实际实现，不需要动态接口值。按 [RFC 0071](../../docs/rfcs/0071-zero-sized-values.md)，当前 Sharpest 四个空转换器与 Rust 对应类型均为0 B／align1；初次冻结批次的1 B／Rust0 B差距保留在原专题与归档中，不改写历史产物。有效输入的结果对齐不代表非法描述符退出码相同：Sharpest 使用现有失败出口，Rust 参考使用 abort。

示例见[接口字段转换](../../examples/interface-constraints/README.md)，契约见 [RFC 0070](../../docs/rfcs/0070-static-interface-constraints.md)，本机验证与生成代码分析见[专题记录](../../docs/2026-12-26-接口约束与静态分派.md)。生成物按根 AGENTS.md 存放在忽略目录，不进入 Git。
