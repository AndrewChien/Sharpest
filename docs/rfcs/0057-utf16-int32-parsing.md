# RFC 0057：UTF-16 的默认 Int32 字段转换

状态：原型。关联：根设计文本迁移/E06、真实模块/E08、RFC 0040、0052、0053。

## 接口与来源

源码库 `lib/Sharpest.Text/Utf16Parser.sp` 提供：

```csharp
public static bool TryParseInt32(ReadOnlySpan<char> data, out int value)
```

完整名称为 `Sharpest.Text.Utf16Parser.TryParseInt32`。调用者显式传入该 `.sp` 文件，以现有多文件方式编译。输入直接来自 char[]、Utf16String.AsSpan 或 CSV CurrentField，无需转为 UTF-8 或拥有字符串。

本接口的行为对齐固定 TinyCsvParser 提交 `1dd89c087df09f0547e449e3d10c5f563d33ee3e` 的默认 Int32Converter：InvariantCulture、NumberStyles.Integer。原始 Int32Converter、NonNullableConverter、ITypeConverter、SpanExtensions 和测试要求保存在 third_party/tinycsvparser，保持本地固定检出的原始字节。它是恢复默认字段转换能力的一步；自定义格式/区域、转换器类的泛型继承与原始公开 API 继续实现。

## 文法与结果

记 `W` 为 U+0020 或 U+0009 至 U+000D，`D` 为 ASCII `0` 至 `9`，`Z` 为 U+0000。整段输入必须满足：

```text
W* [+-]? D+ W* Z*
```

结果范围为 -2147483648 至 2147483647；前导零数量不限，正负零均成功。成功返回 true 并写结果，失败返回 false 并把 out 值写为零，不能留下调用前的旧值或部分累计值。

只有 ASCII 正负号和数字被接受。所有码元都按原值读取；Unicode 空白（如 NBSP）、Unicode 数字、BOM、Unicode 减号、孤立代理项、小数、分组、指数和内部空白均不属于此文法。尾部 NUL 是原始默认整数转换的行为：`1\0`、`1 \0\0` 成功，`1\0 `、`\01` 失败；不能把它改为任意截断或对整段调用 Unicode Trim。

现有 Utf8Parser 的严格 `[+-]?[0-9]+` 文法保持原有契约。二者服务不同输入语义；将 UTF-16 输入转码后交给该严格入口会改变默认 CSV 转换行为。

## 数值与所有权

实现使用非正累计，乘十前检查下界，减数字前检查对应正负极限；计算保持在 Int32 可表示范围内。最后仅在非负分支取反，该分支排除 int.MinValue。检测不依赖回绕或溢出异常。

库只读取输入，保持 O(1) 额外空间，无解析器堆分配，不保存输入、不转码、不接管所有权。无效输入可提前返回，因此不提供恒定时间性质。调用遵守只读视图的现有 loan 和 out 独占写入规则；最后使用之后可重新使用 scratch、修改数组、MoveNext 或 Reset。

## 原生验证边界

原生 Parse 适配器使用现有 char 只读导出和复制输出 out int。所有外部指针形状在访问之前检查；char 非空指针即使长度为零也需两字节对齐，out 需非空且四字节对齐。输出可以覆盖输入；函数在读取结束后复制结果，不能因为 Rust 对照而隐式收紧 ABI。

同一库源码作为 C# 输入执行，并与真实原始默认转换器逐项比较。输入覆盖全部 65,536 码元的六种位置、短文法组合、整数边界邻域、固定种子输入和长前导零。独立 Python 以显式文法和任意精度整数重放完整记录，检查输入顺序和每个返回字段。

Rust 直接处理同一 u16 输入，以独立的 u32 checked 累计实现相同文法，保留实际 DLL/IR/汇编和调用输出。借用解析的堆观察有独立 IAT 正控制；构造输入的 Buffer 包装器另测，不把包装器分配归于解析器。代码大小、无额外分配或正确性不替代运行计时、完整进程内存、GC 比较或整体语言验收。
