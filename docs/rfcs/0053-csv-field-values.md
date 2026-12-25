# RFC 0053：CSV 字段视图与调用者缓冲区反转义

状态：原型。扩展 RFC 0052 的同步 `CsvBufferReader`，不改变源语言语法。

固定上游 `CsvRow` 保存两个视图和选项，属于 `readonly ref struct`；`GetSpan` 在需要反转义时先创建 .NET UTF-16 字符串。Sharpest 当前尚无该 ref struct、视图字段及 UTF-16 字符串 API，不能直接复制原始公开接口。此阶段在 `TinyCsvParser.Native.CsvBufferReader` 上提供三个只读接收者方法：

```csharp
int CurrentFieldCount();
int CurrentFieldLength(int index);
ReadOnlySpan<char> CurrentField(int index, Span<char> scratch);
```

长度与内容按上游 `CsvRow.GetSpan` 的 UTF-16 码元计算。索引大于等于当前有效范围数返回长度零/空视图，包括首次读取前、Reset 后、EOF 后、注释和无有效前缀的错误记录。负索引沿用数组边界 panic 70。错误记录只允许访问已经切分成功的字段前缀；未闭合 EOF 错误没有字段。

当 `NeedsUnescape=false` 时，`CurrentField` 直接切片输入：有引号且原始长度至少为二时移除首尾各一码元，否则原样返回。此路径不写 scratch，允许零长 scratch。当 `NeedsUnescape=true` 时移除首尾引号，扫描内容；仅当当前码元等于 EscapeChar 且下一码元等于 QuoteChar 或 EscapeChar 时消耗两个码元，输出下一个。其余码元原样保留。反转义不进行 Unicode 标量验证、编码、换行转换或空白裁剪，孤立代理项与 NUL 均可保留。

必须服从上游 tokenizer 的标志，而不能因为看到两个 escape 就自行解码。特别是反斜线模式下，上游仅在转义序列包含 quote 时设置 NeedsUnescape：只有 `\\` 的字段仍保留两个反斜线；同字段若另含转义 quote，反转义遍历才同时折叠 `\\`。本接口保留这个行为，不擅自修复上游。

反转义前先计算精确长度并通过 `scratch.Slice(0,length)` 检查容量。容量不足 panic 70，且发生在任何 scratch 写入之前；足够时只写有效前缀，尾部不变。调用者可复用一个足够大的缓冲区，或先查询长度后分配。查询不修改状态、不创建输出数组；取值也不在库内创建输出数组或字符串。是否无实际分配仍须以真实资源轨迹验证，不能由源码推导整体内存达标。

返回视图只读，候选来源是读取器输入与 scratch 的并集。现有静态借用检查会保守保护两者，包括普通字段与越界空字段；返回视图最后使用前，不能 MoveNext、Reset、移出读取器、覆盖 scratch、写入 scratch 或再次独占借用同一 scratch。只读元数据调用仍可执行。最后使用后可复用缓冲区并继续读取；想跨记录保留字段时，调用者应在推进前显式复制到独立拥有存储。本阶段没有按运行时标志收窄候选来源的证明。

此 API 不恢复原始 `CsvRow` 构造函数、Count 属性、GetString 或隐式字符串分配，也不开放通用 ref struct、视图字段、stackalloc、类型转换器、泛型映射或流/编码。原始接口迁移成本继续单列，完整 TinyCsvParser 与 E08 不因本阶段而验收。

验证必须直接编译固定原始 CsvRow/同步逻辑读取/切分方法作 oracle，核对 GetSpan 和 GetString 的完整码元、普通与转义字段、自定义分隔符/引号/转义符、原始标志行为、跨行、错误前缀与空状态；覆盖 scratch 有效前缀/尾部、精确容量、最后使用、只读限制与 panic。独立 HIR、实际 O0/O2、真实资源轨迹及等价 Rust `u16` 产物分别提供证据，不以函数大小或正确性宣称速度达标。
