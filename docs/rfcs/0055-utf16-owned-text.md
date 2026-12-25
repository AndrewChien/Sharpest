# RFC 0055：拥有型 Utf16String 与独立 CSV 字段

状态：原型。落实设计方案第 8.1 节的显式 UTF-16 拥有文本，依赖 RFC 0043/0054；原生 `string` 继续采用 UTF-8。

`lib/Sharpest.Text/Utf16String.sp` 使用已有语言构造实现 `Sharpest.Text.Utf16String`，不是新内建关键字。其唯一私有负载为 char[]；内容不向调用者暴露可写视图，包装值仍可移动和替换。Length 和索引均按完整 16 位码元计算，保留 NUL、代理对、孤立代理项与任意位模式，不隐式验证、规范化或转码。

| API | 所有权与分配 |
| --- | --- |
| `Utf16String.Empty` | 显式空值，零长数组无需实际分配 |
| `FromArray(char[] data)` | 按值接管唯一数组，不复制负载 |
| `FromChars(ReadOnlySpan<char> source)` | 借用源，复制到精确长度的新数组；非空一次输出分配 |
| `Length` / `this[int index]` | readonly getter / 索引器；负或超界索引 panic 70 |
| `AsSpan()` | readonly receiver，返回只读借用视图 |
| `Clone()` | readonly receiver，显式深复制；空值无需实际分配 |
| `IntoArray(Utf16String value)` | 消费整个值，转交原数组，不复制、不缩容 |

遵守唯一拥有规则：赋值和值传参移动，借用参数使用 in/ref；移动后的源不能继续使用。AsSpan 保护拥有者及其存储至最后使用，期间不能覆盖或 IntoArray。FromArray 也不能接管仍有活跃视图的源。数据不可写不代表包装值可隐式共享或复制。当前普通拥有数组没有合法 default，因此该库类型需使用显式 Empty/工厂，不能使用 default 或未初始化的 new()。正常路径按已有拥有 struct 规则释放唯一数组；panic abort 不承诺清理。

`modules/TinyCsvParser/CsvFieldValues.sp` 提供独立适配入口：

```csharp
Utf16String CsvFieldValues.ReadOwned(in CsvBufferReader reader, int index);
```

普通字段复制当前只读内容到精确数组；需要反转义时直接分配最终长度的数组，调用既有 CurrentField 解码后将该数组交给 Utf16String，不再做第二次输出复制。空或超出字段数的非负索引返回 Empty；负索引 panic 70。有效字段范围、错误前缀和上游 NeedsUnescape 细节沿用 RFC 0053。返回值独立拥有存储，不再借用读取器；可跨 MoveNext、EOF、Reset 保存，亦可存入 List 并正常释放。该单独文件显式依赖 Utf16String，不改变既有缓冲区接口的源文件依赖。

此阶段没有原生 UTF-8 string 与 Utf16String 的隐式转换、UTF-16 字符串字面量、转码、插值/拼接、内容相等/哈希运算符或完整 System.String API。它不恢复原始 CsvRow ref struct、GetString 返回类型、泛型转换器、流/编码或完整包。C# 差分只能作为值语义对照：宿主 C# 数组本身可以共享，Sharpest 的移动与借用限制须单独验证。

验收须直接对照 .NET string 的完整码元，覆盖全 65,536 位模式、长度/索引、Clone 独立性、数组接管/提取、只读与寿命拒绝、正常清理，并对固定原始 CsvRow 的字段内容在 EOF/Reset 后复核。资源轨迹须验证精确输出请求、接管/提取无额外分配及反转义无二次输出复制；Rust 使用等价 Box<[u16]>，分别保留真实原生产物、完整观察和测量边界。总进程内存、计时及完整设计验收继续独立进行。
