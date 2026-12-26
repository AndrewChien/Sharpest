# CSV 列映射的 Rust 主对照

对同一两列行分别调用泛型列映射和直接 Utf16Parser 路径，比较完整值、布局、实际 Windows 堆请求和生成代码。Sharpest 的 ICsvFieldMapping getter／转换方法采用静态分派；Rust 使用泛型 trait。C# 编译同一份 `.sp` 模块和工作负载，提供补充值语义检查。

```powershell
pwsh -File eng/check-csv-field-mapping.ps1 -OutputDirectory artifacts/csv-field-mapping-new
py -X utf8 benchmarks/csv-field-mapping/verify.py artifacts/csv-field-mapping-new
py -X utf8 -O benchmarks/csv-field-mapping/verify.py artifacts/csv-field-mapping-new
```

输出目录必须全新。脚本锁定还原宿主并构建 Sharpest O0／O2、Rust opt-level0／2。Rust 为 edition2024、panic=abort、单 codegen-unit、target-cpu=x86-64，无 LTO／PGO；工具链版本保存在输出中。Sharpest 使用项目固定 LLVM，工具链版本可能不同，应保留这个差异。宿主固定 .NET 10.0.10。

每个实现保存131,630条 JSONL 输入／输出记录，覆盖全部65,536个单 UTF-16 码元、两个转换模式、Int32 边界、NUL／空白／孤立代理项、带引号／反转义、两列选择和非负缺列。每条记录包含映射与直接路径的完整状态和输出，共263,260个输出；gzip 只用于归档压缩。宿主以固定 InvariantCulture 的 .NET Int32 解析核验；独立 Python 用十进制文法、范围和明确的 Unicode 空白集合再核验，并检查输入矩阵完整性。

四个原生 DLL 各有32条 HeapAlloc／HeapReAlloc／HeapFree 观察。buffer／direct_buffer 构造相同输入数组、两个范围及 scratch，包含空输入和七档非空长度、两个模式。观察在模块加载和预热之后开始；记录请求字节、HeapSize、峰值及全部释放。映射配置自身不应增加这些缓冲区之外的堆存储。两方分配 flags 和初始化策略可能不同，不能只比较请求总量而忽略该差异。

Rust 的转换器和映射采用零大小字段及 repr(C) 布局，范围也是 repr(C)。layout 探针保存实际 size／align／字段偏移；Sharpest 原生发射另有逐类型 LLVM 布局核验。布局主对照限映射配置、转换器和范围；Rust探针内部行只保留任务所需的input／ranges，Sharpest调用完整CsvRow（另含选项与位置元数据），不能把前几项一致推广为完整行或栈临时表示相同。实际 DLL、对象、生成前后 IR、Rust 汇编以及输出摘要都保留在输出目录。反汇编必须读取这些实际 DLL，不能拿 .NET JIT／NativeAOT 代替 Rust 主对照。

本入口没有正式计时，不据代码字节数、输出一致或请求量相同宣称运行性能达标；也没有测进程总内存、allocator 元数据、GC 速度或构建提速。比较输入域不包含非法指针、负列号、坏范围和容量不足；这些由语言／模块测试另行验证，Rust 的 abort 与 Sharpest panic 70 不视为相同错误 ABI。这里验证的是原生字段映射，完整上游泛型实体映射仍待实现。结果及失败记录见[专题](../../docs/2026-12-26-接口getter与CSV列映射.md)。
