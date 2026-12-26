# RFC 0061：CsvRow 的显式文本所有权

状态：原型。使用 RFC 0055 的拥有文本、RFC 0059 的只读借用聚合和 RFC 0060 的范围表达式实现实际行接口，不新增语言语法。

固定上游为 TinyCsvParser 提交 `1dd89c087df09f0547e449e3d10c5f563d33ee3e`。原始 `CsvRow.GetSpan` 在反转义时返回新建 .NET 字符串的隐式视图；其存储寿命依赖托管引用。当前唯一所有权实现必须显式表达输出存储，不能把临时拥有文本隐式转换为可逃逸 Span。

`modules/TinyCsvParser/CsvRow.sp` 提供 `TinyCsvParser.Native.CsvRow`：

```csharp
public readonly ref struct CsvRow
{
    public CsvRow(ReadOnlySpan<char> line, ReadOnlySpan<CsvFieldRange> ranges,
        CsvOptions options, int recordIndex, int lineNumber);
    public int RecordIndex { get; }
    public int LineNumber { get; }
    public int Count { get; }
    public int GetSpanLength(int index);
    public ReadOnlySpan<char> GetSpan(int index, Span<char> scratch);
    public Utf16String GetString(int index);
}
```

两个只读视图字段、Copy 选项、元数据与构造形状保留。命名空间改为 Native，避免把有源码差异的接口与原始 Models 类型混淆。类型继续遵守只读借用聚合的栈约束、整体来源和非词法寿命；不包含拥有成员、隐式输出所有者或运行期借用表。构造只安装视图和 Copy 字段，不创建行缓冲区。

## 借用字段

`GetSpanLength` 按原始 `GetSpan` 计算完整 UTF-16 码元长度。非负缺失索引返回零。有效范围必须通过原始行 Slice 的边界检查；负索引、无效范围或反转义所需的两端码元缺失，按当前原生 panic 70 终止。

`GetSpan(index,scratch)` 保留原始判断顺序：先检查非负缺失，再取原始范围；NeedsUnescape 优先于 IsQuoted。需要反转义时取 `raw[1..^1]`，按选项扫描，仅折叠 escape 后跟 quote 或 escape 的码元对；其余码元保留。先计算精确长度，再取得 `scratch[..length]`，容量不足时尚未写入 scratch。足够时只写有效前缀，尾部不变。

无需反转义时，有引号且原始长度至少为二才去掉首尾，否则原样返回。此路径不写 scratch，允许 `Span<char>.Empty`。非负缺失返回独立静态空视图。

返回来源契约保守包含行的全部底层来源与 scratch：包括非转义和缺失分支，也不根据运行时标志缩小权限。结果或任何行副本仍有后续使用时，不能修改、覆盖、移动或释放相关来源；全部相关借用最后使用后恢复权限。返回只读视图不产生输出分配。

## 拥有字段

`GetString(index)` 返回唯一拥有的 `Sharpest.Text.Utf16String`，保留原始 GetString 的判断顺序：

1. 非负缺失返回 Empty。
2. IsQuoted 为 false 时原样复制，即使 NeedsUnescape 为 true。
3. 已加引号但无需反转义时，原始长度小于二返回 Empty，否则复制去掉首尾后的内容。
4. 已加引号且需要反转义时，先求精确解码长度，再分配最终数组并直接填充，最后转交 Utf16String。

第二项与 GetSpan 的行为有意不同，不能把 GetString 实现为无条件复制 GetSpan。手工构造不一致标志时仍保留原始区别；tokenizer 的正常输出不是忽略该区别的理由。

非空输出只有一次精确长度的输出数组分配，不经过第二个中间输出数组；空输出无需实际输出分配。原始行、范围和调用者 scratch 不属于返回值；可在最后使用行后修改输入、推进或重置读取器，也可直接从函数返回文本。Utf16String.AsSpan 仍借用其拥有者，不能让临时拥有文本的视图逃逸。分配与释放的实际保留情况须另用原生产物验证。

NUL、代理对、孤立代理项、组合字符和换行都按完整 16 位码元保留，不验证 Unicode 标量，不规范化或转码。

## 与读取器组合及迁移边界

可以使用现有读取器构造行：

```csharp
CsvRow row = new(reader.CurrentText(), reader.CurrentRanges(), options,
    reader.CurrentRecordIndex(), reader.CurrentLineNumber());
var retained = row.GetString(0);
// row 及其借用结果最后使用后，才可 MoveNext / Reset。
```

options 由调用者保存并与读取器一致；这里没有给读取器增加隐藏状态或隐式文本缓存。既有 `CsvBufferReader`、`CsvFieldValues.ReadOwned` 接口和源文件依赖保持各自契约；ReadOwned 按原始 GetSpan 取值，其名称不代表任意手工范围下的原始 GetString 判断顺序。

这是行构造、元数据和字段文本行为的显式所有权适配。GetSpan 增加 scratch 参数，GetString 返回类型改变，异常改为原生 panic；原始 stackalloc、System.String API 和隐式托管寿命没有照搬。流、编码、通用转换器、泛型映射、异步、完整包和 E08 仍需实现，不能宣称完整源码兼容。

验收覆盖固定原始 C# 的完整值差分、全部码元域、不同标志和自定义选项、精确/不足容量、正常与异常边界、借用失效拒绝、拥有结果跨源修改/读取器操作/函数返回、HIR 与实际 O0/O2、真实资源轨迹及等价 Rust 的输出、堆请求和实际机器码。代码大小、请求 payload 相同和正确性通过均不能替代计时、完整进程内存、GC 比较、编译成本或独立安全评审。
