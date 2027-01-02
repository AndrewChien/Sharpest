# 用户枚举来源的 List.InsertRange

示例将用户 Numbers 来源插入已有 List 中间，保留原前后缀和备用容量；随后演示末尾插入。依次输出5、8、7、1、9、1、7、2，正常退出0。实例 GetEnumerator 对真实来源的 Calls 只递增一次。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/pattern-list-insert-range/PatternListInsertRange.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/pattern-list-insert-range/PatternListInsertRange.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/pattern-list-insert-range/PatternListInsertRange.spproj --profile release
~~~

interpret 另打印入口结果0。接收者先求一次，实参按源码顺序各求一次；空来源也在取得枚举器前验证下标。Current 与目标元素保持严格身份，独立拥有值可转交，拥有引用不能隐式移动。

未知长度来源只枚举一次，先追加再原地调整新增段与原后缀的顺序，调整搬移量线性且没有额外目标缓冲区。目标独占借用覆盖整个调用，来源不能保留跨插入的目标视图或元素引用；直接连续来源仍沿原批量路径。完整契约见 [RFC 0317](../../docs/rfcs/0317-pattern-list-insert-range.md)。
