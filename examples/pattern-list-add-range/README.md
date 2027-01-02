# 用户枚举来源的 List.AddRange

示例向有原始前缀的 List 追加用户 Numbers 来源，展示容量复用、单次 GetEnumerator，以及在来源表达式中读取目标 Count 后创建独立来源。依次输出4、8、10、1、8、4，正常退出0。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/pattern-list-add-range/PatternListAddRange.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/pattern-list-add-range/PatternListAddRange.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/pattern-list-add-range/PatternListAddRange.spproj --profile release
~~~

interpret 另打印入口结果0。Current 须与目标元素保持严格类型身份；独立拥有结果可转交给目标，引用拥有元素不能被隐式移动。目标位置和来源各求值一次，每轮 MoveNext 成功后只读取一次 Current。

未知长度逐项 Add、按需增长，无中间收集缓冲区或最终缩容；原连续来源仍使用批量复制。来源若保留目标缓冲区的借用，会与追加独占权限冲突，即使当前容量足够或枚举为空也不能借此绕过。协议、顺序及范围见 [RFC 0316](../../docs/rfcs/0316-pattern-list-add-range.md)。
