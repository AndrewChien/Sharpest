# RFC 0052：同步可复用 CSV 缓冲区读取器

状态：原型。推进固定 TinyCsvParser 的逻辑记录和外层读取步骤，以已有语言能力实现实际库；完整包与 E08 分别验收。

`TinyCsvParser.Native.CsvBufferReader` 是唯一拥有型 struct，接管 `Create(char[] input, CsvOptions options, int capacity)` 的 UTF-16 数组，保存选项并分配可复用 CsvFieldRange 缓冲区。该 API 显式接收完整缓冲区，不能冒充上游 Stream/Encoding/泛型映射接口；没有编码检测或 BOM 剥离。字符语义沿用完整 UTF-16 码元域。

`MoveNext(out CsvMappingError? error)` 返回是否产生下一条可观察记录。`CurrentKind()` 区分 Data、Comment、Error；`CurrentRecordIndex()`、`CurrentLineNumber()`、`CurrentLinesConsumed()` 提供原始记录/物理行语义。注释产生独立记录，索引为 -1，不消费数据索引或表头；SkipHeader 跳过第一条非注释且非未闭合错误记录。普通切分错误消费数据索引，保留已经写入的字段前缀和原始拥有错误。EOF 未闭合引号生成原始消息和 ColumnIndex=0，沿用上游先于表头处理的顺序。

逻辑记录按上游同步 ReadLogicalRecordSync 规则处理：物理行支持 CR、LF、CRLF，最后一行可无终止符；只有字段起始引号开启跨行引用，转义在物理行内识别。首物理行为注释时，其中引号不影响记录边界。引号内保留精确原始行分隔符，不重新编码或规范化。注释前导空白使用 .NET char.IsWhiteSpace/TrimStart 的 BMP 空白集合，与异步字节路径仅跳过空格/TAB 的规则分别处理。空文件无记录，空物理行是正常空字段记录。

`CurrentText()` 与 `CurrentRanges()` 返回只读借用视图。文本直接切片输入，无逐行 StringBuilder 或文本复制；字段范围相对当前记录起始位置，保留外层引号的原始 Start/Length 和 IsQuoted/NeedsUnescape，不自动反转义。字段缓冲区不足时，从零到一、此后倍增并重新切分，正常路径按已有所有权规则释放旧缓冲区。容量增长只用于该显式 native API，不声称等于上游 ArrayPool 的租赁大小、峰值或成本。

读取器仍可移动，不能隐式复制；存活文本或范围视图阻止 MoveNext/Reset 和移出拥有者。只读元数据调用不改变状态。`Reset(char[] input)` 接管新输入、释放旧输入，保留选项及已有字段容量；记录、行号和表头状态重新开始。首次读取前、EOF 后与 Reset 后，HasCurrent=false，文本/范围为空，记录索引=-1，行/消耗数为零。重复 EOF 不产生记录或错误。

错误结果通过 out 转交调用者，后续读取不会使已移出的错误文本失效。所有权侧按正常路径清理输入、范围和错误；现有 UTF-8 消息无法编码孤立 UTF-16 代理项时沿用 panic 70，不能静默替换。panic abort 不承诺清理。当前不增加用户可恢复 OOM 或未实现的安全机制。

验收须直接执行固定原始 ReadLogicalRecordSync、LineReader、SplitLine/IsEscapeSequence/IsComment 源码作 oracle，逐记录核对完整 UTF-16、每个字段、索引/行号/消耗行数和错误 UTF-8，覆盖表头、注释、转义、跨行、空/末条及容量零/扩容；同时验证借用拒绝、Reset、EOF、正常清理和实际原生 O0/O2。Rust 主对照保留相同任务与所有权表示的实际产物及完整观察；不据正确性、无逐行复制或少量代码推导完整速度/内存达标。
