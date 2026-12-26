# RFC 0065：默认布尔与可空 UTF-16 字段转换

状态：原型源码库。关联：RFC 0048、0053、0057、0061；设计 E06／E08。

## 接口与迁移范围

显式加入 `lib/Sharpest.Text/Utf16Parser.sp` 后可调用：

```csharp
public static bool TryParseBoolean(ReadOnlySpan<char> data, out bool value)
public static bool TryParseNullableBoolean(ReadOnlySpan<char> data, out bool? value)
public static bool TryParseNullableInt32(ReadOnlySpan<char> data, out int? value)
```

完整类型名为 `Sharpest.Text.Utf16Parser`。这些是固定 TinyCsvParser 提交 `1dd89c087df09f0547e449e3d10c5f563d33ee3e` 的默认 BoolConverter、NullableBoolConverter、NullableInt32Converter 的行为适配接口。原始源码、依赖、需求测试和指纹保存在 `third_party/tinycsvparser`。原有 `TryParseInt32` 契约不变。

本轮继续使用已有 C# 的 `bool?`／`int?`／`out` 语法，不增加编译器内建转换特例。原始泛型继承／接口、TypeConverterProvider、映射实体、可配置区域／格式／真假 token 及完整公开类 API 尚未迁移。这些静态入口不代表完整 TinyCsvParser 或 E08 已完成。

## 布尔与可空行为

默认布尔只接受完整的 ASCII `true` 或 `false`，忽略字母大小写。它不修剪首尾空白，不丢弃尾部 NUL，不接受 `0`／`1`。该接口对齐默认 CSV 转换器；它和 .NET `bool.TryParse` 的空白处理不同，不作为后者的替代实现。

可空入口首先判断整个输入是否为空或全为 Unicode 空白；此时返回 true，输出 null。空白集合对齐本项目固定 .NET 10.0.10 的 `char.IsWhiteSpace(char)`：U+0009–000D、U+0020、U+0085、U+00A0、U+1680、U+2000–200A、U+2028、U+2029、U+202F、U+205F、U+3000。NUL、BOM、U+180E、U+200B 和代理码元不属于空白。

非空白输入分别采用默认布尔规则或 RFC 0057 的整数文法与 Int32 范围。可空整数没有把 Unicode 空白修剪后再交给整数转换：NBSP 单独出现成功得到 null，NBSP 加数字仍然失败。

| 输入 | bool | bool? | int? |
| --- | --- | --- | --- |
| 空输入／全 Unicode 空白 | 失败，false | 成功，null | 成功，null |
| `TrUe` | 成功，true | 成功，true | 失败，null |
| `false` | 成功，false | 成功，false | 失败，null |
| ` true ` | 失败，false | 失败，null | 失败，null |
| `1` 后接 NUL | 失败，false | 失败，null | 成功，1 |
| 单独 NUL | 失败，false | 失败，null | 失败，null |
| `2147483648` | 失败，false | 失败，null | 失败，null |

每条正常返回路径都写入输出。无效布尔输出 false，无效可空值输出 null，不能留下调用前的旧值；成功的 false、成功的 null 与失败分别通过返回布尔和可空标签区分。

## 所有权、资源与外部适配

输入直接借用 char[]、Utf16String.AsSpan 或 CSV CurrentField 的 UTF-16 码元；不接管、转码或保存输入，不分配解析器堆对象。可空值使用现有 Copy 值表示。最坏扫描时间为 O(n)，辅助空间 O(1)；不同输入可以提前返回，不提供恒定时间性质。

调用沿用已有视图来源和 out 独占写入规则。最后使用后可复用 scratch、推进读取器或 Reset。外部基准的 C 适配器使用只读 char 指针／长度、模式和复制输出 out int；输出可与输入重叠，因为读取完成后才复制结果。该适配器的整数状态编码只是测量接口，不是可空值的稳定 C ABI 或泛型 ABI。

验收分别覆盖固定原始转换器、C# 同源执行、HIR、native O0/O2、独立 Rust、完整码元位置、失败清空输出、CSV 字段生命周期、正常清理及实际分配观察。耗时、进程内存、GC 比较和完整模块验收分别记录，不能由解析器零分配或正确性替代。
