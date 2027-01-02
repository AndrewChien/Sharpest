# 用户枚举来源的 List 构造

示例通过 `new List<int>(source)` 和目标类型 `new(collection: source)` 单次枚举用户 Numbers 来源，构造结束后再执行 Add 初始化项。依次输出4、4、10、1、5、8，正常退出0；前一个来源仅调用一次 GetEnumerator，后一个结果展示未知长度枚举沿原增长规则保留备用容量。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/pattern-list-construction/PatternListConstruction.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/pattern-list-construction/PatternListConstruction.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/pattern-list-construction/PatternListConstruction.spproj --profile release
~~~

interpret 另打印入口结果0。Current 须与目标元素保持严格类型身份；需要逐元素隐式转换时使用[集合表达式展开](../pattern-collection-spreads/README.md)。枚举器按正常作用域清理，独立拥有 Current 可以转入结果，借用拥有 Current 不能被隐式移动。

连续来源仍使用精确容量批量复制。用户枚举构造按需增长并保留容量，不采用集合表达式的最终精确缩容规则。协议、容量参数优先级、泛型保持与限制见 [RFC 0315](../../docs/rfcs/0315-pattern-list-construction.md)。
