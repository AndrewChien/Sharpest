# 从 .NET 调用 UTF-16 原生编辑距离模块

这是固定上游 Fastenshtein 静态模块的实际迁移示例。[来源与迁移范围](../../modules/Fastenshtein/README.md)单独记录，不能将此示例视为整个包已兼容。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build-library modules/Fastenshtein/StaticLevenshtein.sp --export distance=Fastenshtein.Levenshtein.Distance --profile release -o artifacts/fastenshtein.dll
dotnet restore examples/fastenshtein/host --locked-mode
dotnet run --project examples/fastenshtein/host -c Release -- artifacts/fastenshtein.dll first.txt second.txt
```

宿主通过 CLR File.ReadAllText 读取两份文本文件，默认使用严格 UTF-8 解码，并按该 API 的 BOM 规则识别编码；得到 UTF-16 char[] 后，在同步调用期间显式固定两份存储，打印 JSON：

```json
{"FirstCodeUnits":6,"SecondCodeUnits":7,"Distance":3}
```

该示例 JSON 对应文件内容分别恰为 `kitten` 和 `sitting`，不含末尾换行。文件全部内容参与比较，包括换行和 NUL。读取、解码和宿主数组属于采用边界成本；原生 ABI 本身不复制或转码输入。UTF-8 文件不能表示未配对代理项，这类码元由专门的 char[] 正确性语料验证。

原生函数签名：

```c
int32_t distance(const uint16_t *first, int32_t first_code_units,
                 const uint16_t *second, int32_t second_code_units);
```

长度以码元为单位，地址要求 2 B 对齐，`(null,0)` 可表示空输入。调用者保持区域有效并负责固定与释放，多个只读区域可以重叠。形状检查不证明任意外部地址可读；完整边界见 [RFC 0043](../../docs/rfcs/0043-char-utf16-exports.md)。

普通原生示例 [Program.sp](Program.sp)包含 ASCII、补充平面字符和未配对代理项，通过 `eng/verify.ps1` 与迁移模块一同编译执行。
