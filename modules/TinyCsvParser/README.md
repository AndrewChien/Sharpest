# TinyCsvParser 原生缓冲区读取与字段切分

这是固定 TinyCsvParser 提交 `1dd89c087df09f0547e449e3d10c5f563d33ee3e` 的部分迁移。它提供同步 UTF-16 缓冲区逻辑记录读取、单行字段范围切分与原始拥有错误记录；整个包、原始反射映射API、编码/流和异步尚未迁移。

`CsvFieldRange.sp`、`CsvMappingError.sp` 直接复制自 [固定原始模型](../../third_party/tinycsvparser/upstream.json)，保持源码字节与命名空间，仅将后缀改为 `.sp`。保留上游 MIT 版权声明，授权见 [LICENSE](../../third_party/tinycsvparser/LICENSE)。

`CsvTokenizer.sp` 派生自原始 SplitLine/IsEscapeSequence，保留状态迁移、范围写入、两条错误消息和提前返回。适配为 public static 入口、显式 `in CsvOptions`，原来的 `_options` 改为该实参；CsvOptions 已移回原始 Models 命名空间，恢复只读位置记录、Delimiter/QuoteChar/EscapeChar/SkipHeader/CommentCharacter 五字段、可选参数及 Default/Rfc4180 静态预设；仅明确删除尚无原生实现的 Encoding 字段、using 和对应实参。SkipHeader/CommentCharacter 由外层读取器解释，原始 SplitLine 不使用它们。完整 Encoding/流处理仍未支持。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-owned-errors/Program.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp --profile release
```

入口为 `TinyCsvParser.Native.CsvTokenizer.SplitLine`，范围和错误类型位于原始 `TinyCsvParser.Models` 命名空间。错误为 null 表示无错；非空时可显式转换为 CsvMappingError，移动其拥有值，再借用 Value 或显式调用 ToString。普通属性读取不会隐式克隆错误文本。

此入口在错误发生时生成原始消息；成功路径不生成消息。需要先取得错误位置、以后再格式化的调用者，可使用独立的 [元数据探针](../../examples/csv-state-machine/README.md)。错误字符是孤立 UTF-16 代理项时，上游 .NET string 可以保留它，本入口的 UTF-8 消息构造明确 panic 70；元数据路径仍可保留该码元。原始叶函数并不自行拒绝行尾未闭合引号，完整上游读取器另有处理。

记录的移动、借用、默认字符串差异与限制见 [RFC 0050](../../docs/rfcs/0050-owning-records.md)，静态 getter 与位置默认参数见 [RFC 0051](../../docs/rfcs/0051-static-getters-record-defaults.md)。这不是完整 RFC 4180 解析器，也不代表第二个完整真实模块已经验收。

## 可复用缓冲区读取器

[CsvBufferReader.sp](CsvBufferReader.sp) 接管完整 char[] 输入和显式初始字段容量，支持 CR/LF/CRLF、引号内原始换行、注释、跳过表头、末条记录、错误记录、范围缓冲区扩容与 Reset。CurrentText/CurrentRanges 返回借用视图，最后使用结束后才能前进或重置；文本直接切片输入，无逐行复制。注释保留索引 -1，数据与错误分别按原始规则维护记录索引和物理行号。字段范围/标志仍可直接访问，字段值接口见下节；原生实体映射见末节。

[完整运行示例](../../examples/csv-reader/README.md)与 [RFC 0052](../../docs/rfcs/0052-csv-buffer-reader.md)说明接口、寿命和 EOF 状态。该缓冲区 API 明确区别于上游完整 Stream/Encoding/泛型 API；完整包与 E08 继续进行。

## 字段值与反转义

`CurrentFieldCount()`、`CurrentFieldLength(index)`、`CurrentField(index,scratch)` 提供实际字段内容。普通字段直接借用输入并移除外层引号；需要反转义时按固定原始 CsvRow.GetSpan 的标志和规则写入调用者的 UTF-16 scratch，保留 NUL、孤立代理项及原始换行。可以复用 scratch，尾部不变，容量不足在写入前 panic 70。结果只读，保守保护读取器和 scratch 至最后使用。

[字段示例](../../examples/csv-fields/README.md)与 [RFC 0053](../../docs/rfcs/0053-csv-field-values.md)说明长度、索引、寿命及原始反斜线标志行为。上游原始 CsvRow 已固定用于 GetSpan/GetString 正确性对照；可直接构造的行适配接口见下节，完整源码兼容和完整包仍未完成。

## 独立拥有字段

[CsvFieldValues.sp](CsvFieldValues.sp) 的 `ReadOwned(in CsvBufferReader reader,int index)` 返回 Sharpest.Text.Utf16String，可在 MoveNext/Reset 后保存。普通字段精确复制一次，转义字段直接解码到最终数组；空字段不需实际输出分配。此文件显式依赖 [Utf16String.sp](../../lib/Sharpest.Text/Utf16String.sp)，既有读取器命令依赖不变。[运行示例](../../examples/utf16-string/README.md)与 [RFC 0055](../../docs/rfcs/0055-utf16-owned-text.md)说明该独立字段入口的所有权与迁移边界；直接行适配接口见下节。

默认 Int32 字段可直接交给 `Sharpest.Text.Utf16Parser.TryParseInt32(reader.CurrentField(index,scratch),out value)`，不经 UTF-8 转码或临时拥有文本。它对齐固定原始默认转换器的 InvariantCulture/NumberStyles.Integer，包括空白和尾部 NUL，见 [RFC 0057](../../docs/rfcs/0057-utf16-int32-parsing.md)和 [CSV 整数示例](../../examples/csv-int32/README.md)。可配置区域/格式、原始转换器类和泛型映射仍未恢复；下面提供独立原生静态接口入口。

完整同步调用的 Rust 成本、跨 Reset 字段保存、实际堆请求及独立进程内存见[基准入口](../../benchmarks/csv-scan/README.md)与[专题记录](../../docs/2026-12-26-同步CSV完整调用成本.md)。非空任务与空调用分别报告，完整包验收仍未完成。

## 可直接构造的 CsvRow

[CsvRow.sp](CsvRow.sp) 提供 `TinyCsvParser.Native.CsvRow`，保留原始 readonly ref struct 的两个只读视图字段、选项、构造函数、Count、RecordIndex 和 LineNumber。`GetSpan(index,scratch)` 返回输入或调用者 scratch 的借用视图，`GetSpanLength(index)` 支持精确容量查询；`GetString(index)` 返回独立拥有的 Utf16String，已加引号的转义字段直接解码到最终数组。两条字段路径分别保留原始标志判断顺序，包括手工构造不一致标志时的差别。

可从 `reader.CurrentText()` 与 `reader.CurrentRanges()` 构造行，由调用者提供相同 options 和位置元数据。行及其借用结果最后使用后才允许推进读取器；拥有文本可跨推进、Reset 和函数返回保存。直接使用该文件需显式加入 Utf16String 源码；既有读取器入口的依赖不变。见 [运行示例](../../examples/csv-row/README.md)与 [RFC 0061](../../docs/rfcs/0061-csv-row-owned-text.md)。GetSpan 增加参数、GetString 改变返回类型且命名空间改变；System.String、stackalloc、隐式托管寿命与完整包没有照搬。实际从读取器构造行、推进和 Reset 后保存字段的用法见 [行读取示例](../../examples/csv-row-reader/README.md)，完整调用的 Rust 主对照与采用成本见 [基准入口](../../benchmarks/csv-row-scan/README.md)。

默认 bool、bool?、int? 字段还可分别交给 `Utf16Parser.TryParseBoolean`、`TryParseNullableBoolean`、`TryParseNullableInt32`。布尔不修剪空白；可空入口将空字段／全 Unicode 空白视为成功的 null，其他输入严格沿用对应默认转换器，失败将输出写为 false／null。输入直接来自 CurrentField，可在最后使用后复用 scratch、MoveNext 或 Reset。见[完整调用示例](../../examples/csv-conversions/README.md)和 [RFC 0065](../../docs/rfcs/0065-default-csv-conversions.md)；原始泛型转换器类、自定义 token／文化和原始反射映射API仍待迁移。

[CsvFieldConverters.sp](CsvFieldConverters.sp) 新增原生 `ICsvFieldConverter<T>` 和 Int32／Boolean／NullableBoolean／NullableInt32 四个 readonly struct 实现，经 `CsvFieldConversion.TryConvert<TConverter,TValue>(in converter,input,out value)` 静态泛型调用。UTF-16 输入保持借用，复用既有默认解析规则，不装箱或创建接口字典。它位于 TinyCsvParser.Native，未恢复上游 ITypeConverter 的 Type TargetType、反射、基类和完整映射 API；见[接口示例](../../examples/interface-constraints/README.md)和 [RFC 0070](../../docs/rfcs/0070-static-interface-constraints.md)。

`OrdinalBoolConverter.sp` 提供两个只读 UTF-16 token 的 `readonly ref struct` 配置，通过 TryConvert／TryConvertNullable 对齐固定原始 BoolConverter／NullableBoolConverter 的 StringComparison.Ordinal 行为。先处理空／Unicode 全空白，再依次比较真／假 token；不忽略大小写，不丢弃 NUL，非空白且相同 token 时真值优先。配置可复制／转发，token 拥有者在最后使用前须保持有效且只读。用法见 [CSV token 示例](../../examples/csv-ordinal-tokens/README.md)，语义及原始泛型API差异见 [RFC 0066](../../docs/rfcs/0066-ordinal-bool-tokens.md)。Unicode忽略大小写／区域比较与完整映射仍未实现。

## 类型化列映射

[CsvFieldMapping.sp](CsvFieldMapping.sp) 提供 `ICsvFieldMapping<T>`、`CsvFieldMapping<TConverter,TValue>` 和静态 `CsvFieldMapping.TryMap<TMapping,TValue>`。配置接管转换器并保存 ColumnIndex；接口 getter 读取列号，再将 `row.GetSpan(column,scratch)` 直接借用给转换器。内建空转换器不增加映射字段存储，映射对象占4 B；有状态或拥有型转换器沿用其实际布局。失败时 out 也须已初始化，拥有输出仍由调用者管理。

非负缺列按空字段转换，因此可空 Int32 成功返回 null，非可空 Int32 失败写0；负列号和不足 scratch 沿用行接口 panic。此入口没有必需列验证、表头绑定、自动实体构造或错误聚合，也不是上游 ICsvMapping 的完整迁移。用法见[列映射示例](../../examples/csv-field-mapping/README.md)，接口／所有权契约见 [RFC 0072](../../docs/rfcs/0072-interface-getters-field-mapping.md)，Rust 主对照见[验证入口](../../benchmarks/csv-field-mapping/README.md)。

## 可组合实体映射

[CsvEntityMapping.sp](CsvEntityMapping.sp)将列转换组合为整行实体映射。ICsvEntityFactory显式构造完整实体，ICsvMemberSetter消费字段值并通过ref赋值；CsvEntityMapping<TEntity>.Start／Append根据参数推断阶段类型，Map借用配置并返回Result<TEntity,CsvEntityMappingError>。按追加顺序执行，列号读取一次，首个失败后跳过后续阶段；错误保存RecordIndex／LineNumber／ColumnIndex。高层Map失败释放已构造实体，低层TryMap失败仍把完整有效的部分赋值实体交给调用者。

配置可包含拥有状态；Start／Append转交它们，Map按只读契约复用。拥有字段由转换器显式构造，可保存到集合并跨读取器前进／Reset。见[完整读取示例](../../examples/csv-entity-mapping/README.md)、[RFC 0073](../../docs/rfcs/0073-csv-entity-mapping.md)和[Rust主对照](../../benchmarks/csv-entity-mapping/README.md)。原始反射注册、lambda／表达式树、自动表头绑定、错误聚合与整个包仍待迁移，此原生API不宣称ICsvMapping源码兼容。
