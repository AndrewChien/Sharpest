# 固定 TinyCsvParser 源码

仓库与提交、上游路径、MIT 许可证及保存文件的 SHA-256 见 [upstream.json](upstream.json)。这些文件来自 `1dd89c087df09f0547e449e3d10c5f563d33ee3e` 的 Git 检出，保留其检出字节，没有算法或模型改写。

克隆环境的 `core.autocrlf=true` 将上游 Git 对象的 LF 转换为 CRLF。因此此处的 SHA-256 描述仓库实际保存的 CRLF 文件，不能当作上游 Git 对象的字节指纹。原先七个文件均已与该提交的 `git show` 原始字节对照，差异仅为 LF→CRLF，编码、BOM 及其余字节相同。对应两种指纹保存在 `benchmarks/results/2026-12-25-switch-statements-win-x64/upstream-checkout.json`。

`CsvParserTest.cs` 和 `CsvParserLargeColumnCountTest.cs` 用于保留上游需求，未作为完整包测试运行。[SplitLine 适配探针](../../examples/csv-state-machine/README.md)、原始拥有错误入口及[同步缓冲区读取器](../../examples/csv-reader/README.md)已实际执行；完整泛型解析器和公开 Stream/Encoding API 尚未迁移。

新增 LineReader.cs 同样来自固定提交，检出字节与 git show 仅有 LF→CRLF 差异；用于同步读取器的原始逻辑 oracle，指纹已加入 upstream.json。

新增 Int32Converter.cs、NonNullableConverter.cs、ITypeConverter.cs、SpanExtensions.cs 与原始 Int32ConverterTest.cs 均来自同一固定提交，检出字节和 git show 仅有 LF→CRLF 差异，指纹已加入 upstream.json。原始默认转换器直接作为 UTF-16 默认整数行为 oracle；自定义格式/区域和泛型继承尚未迁移。

新增 CsvRow.cs 来自同一固定提交，检出字节与 git show 仅有 LF→CRLF 差异；完整原始 GetSpan/GetString/UnescapeAndCreateString 用于字段 oracle，指纹已加入 upstream.json。原始 ref struct 和字符串公开 API 仍待迁移，当前显式 scratch API 见[字段示例](../../examples/csv-fields/README.md)。

新增 BoolConverter.cs、NullableConverter.cs、NullableBoolConverter.cs、NullableInt32Converter.cs 及三个对应原始测试来自同一固定提交，检出字节和 git show 仅有 LF→CRLF 差异；指纹加入 upstream.json。四份原始转换实现与既有依赖实际编译为语义 oracle。原始 NUnit 测试继续作为需求快照，不冒充完整上游测试运行；默认行为的源码库适配见 [RFC 0065](../../docs/rfcs/0065-default-csv-conversions.md)，非默认真假 token、文化／格式和泛型公开 API 尚未迁移。
