# RFC 0066：借用 UTF-16 的 Ordinal 布尔 token 配置

状态：原型源码库与真实模块适配。关联 RFC 0059、0065；设计 E02／E06／E08。

## 目标与接口

固定 TinyCsvParser 的 BoolConverter 非默认构造测试使用 `StringComparison.Ordinal`，传入 `ThisIsTrue`／`ThisIsFalse`。此 RFC 支持任意 UTF-16 token 的这一完整比较模式，包括独立配置、重复调用、复制与转发。保留原始转换器及基类作为行为 oracle。

显式加入 Utf16Parser.sp 与模块 OrdinalBoolConverter.sp：

```csharp
char[] truth={'Y','e','s'}, falsehood={'N','o'};
var converter=new TinyCsvParser.Native.OrdinalBoolConverter(truth,falsehood);
bool result;
bool ok=converter.TryConvert(input,out result);
bool? optional;
bool optionalOk=converter.TryConvertNullable(input,out optional);
```

转换器是 `public readonly ref struct`，仅包含两个 `ReadOnlySpan<char>` 字段，构造按值接收两段视图。两个普通实例方法分别返回 bool／bool? 结果。使用现有 C# 类型和调用拼写，不增添编译器内建类型或自定义关键字。

源码库同时提供：

```csharp
Utf16Parser.TryParseBooleanOrdinal(data,trueValue,falseValue,out bool value)
Utf16Parser.TryParseNullableBooleanOrdinal(data,trueValue,falseValue,out bool? value)
```

三个输入均为 ReadOnlySpan<char>。静态入口适合一次调用，借用聚合保存需要复用的 token 配置；两者语义一致。RFC 0065 的默认 true／false 忽略大小写接口保持原有契约。

## 完整 Ordinal 语义

沿用固定上游两个基类，先处理空值／全 Unicode 空白，再尝试 token：

| 输入条件 | 非可空 | 可空 |
| --- | --- | --- |
| 空输入或全 Unicode 空白 | false，输出 false | true，输出 null |
| 非空白，与真 token 逐码元相同 | true，输出 true | true，输出 true |
| 非空白，只与假 token 相同 | true，输出 false | true，输出 false |
| 其余输入 | false，输出 false | false，输出 null |

即使空／全空白输入等于某个配置 token，基类处理仍优先。允许空 token、相同 token 或全空白 token；不新增配置合法性限制。真 token 优先，因此非空白且两 token 相同的输入成功为 true。每次返回都写入输出，失败清除旧值。

Ordinal 比较长度及每个16位码元，不修剪、不忽略 NUL、不转码、不规范化、不忽略大小写。代理对与未配对代理码元保持原值；预组合与组合字符序列可以不同。Unicode 空白集合沿用 RFC 0065 固定运行时集合，不把 NUL／BOM／U+200B 当作空白。输入指针为空且长度为零的外部适配映射到空视图；它不表示新增独立的 null 字符串值。

## 所有权与表示

转换器共享借用调用者提供的两个 token，不复制字符，不接管拥有者，也不保存本次待解析输入。两个 token 与输入可以来自同一数组的视图；它们只有只读访问。构造、复制和正常转换没有解析器堆分配。

沿用 RFC 0059 的保守整体来源集合。转换器任一副本、转发结果或条件候选未来仍被使用时，不能修改、移动、覆盖或释放任一 token 来源；最后使用后恢复原权限。不能从局部拥有数组或临时数组返回悬空转换器，不能将其塞入普通堆对象、数组、List 或可空值。方法只返回普通 Copy 结果，解析输入在调用后可以复用，CSV scratch／reader 亦按原借用规则恢复权限。

当前 Windows x64 配置由两个16 B视图组成，32 B、8 B对齐；没有对象头、引用计数或隐藏堆槽。布局须经实际 layout 和 LLVM 核对；优化可消除临时聚合的存储。它不是稳定C ABI，Rust中的等价两个借用切片只用于本批布局和行为对照。最坏时间 O(data长度+真token长度+假token长度)，实际只扫描需要的路径；额外空间 O(1)，不提供恒定时间性质。

## 迁移边界与验收

该适配将原始两个拥有 .NET string 配置改成显式只读借用，保留 `StringComparison.Ordinal` 的转换结果与优先级。没有冒充原始泛型基类、接口、TypeConverterProvider 或映射实体已可原样编译；原始构造API和生命周期仍有明确差异。

此接口名称明确限定 Ordinal；完整 Unicode OrdinalIgnoreCase、CurrentCulture／InvariantCulture 及其 ignore-case 模式尚未实现，不能用 ASCII 大小写折叠替代后宣称兼容。后续需要共享 Unicode／区域比较能力与对应版本契约。默认 RFC 0065 的 ASCII token 特例不代表一般 Unicode 忽略大小写。

验证覆盖固定原始转换器、同源 C#、HIR／native O0/O2、全部码元与配置位置、输入／token／外部输出重叠、失败清空、寿命拒绝与正常恢复、完整CSV读取／推进／Reset、资源轨迹、实际Rust机器码和校准堆观察。性能、进程内存、构建成本、完整模块和GC补充门槛分别验收。
