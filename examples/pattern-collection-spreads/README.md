# 用户枚举来源的集合展开

示例把连续数组和自定义 Numbers 枚举器展开为新数组，并把 int Current 隐式拓宽为 long 存入 List。依次输出 7、4、3、3、4，正常退出0；List 的容量精确等于最终 Count。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/pattern-collection-spreads/PatternCollectionSpreads.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/pattern-collection-spreads/PatternCollectionSpreads.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/pattern-collection-spreads/PatternCollectionSpreads.spproj --profile release
~~~

interpret 另打印入口结果0。每个用户来源只枚举一次，Current 每轮读取一次，枚举器沿正常作用域清理。拥有 Current 可以转交给结果；借用拥有 Current 不能被隐式移动。

未知长度来源通过私有可增长缓冲区构建，可能产生重分配和最终缩容；纯连续展开仍使用原精确长度路径。未知长度的 Span／ReadOnlySpan 目标尚未开放。协议、求值顺序和范围见 [RFC 0314](../../docs/rfcs/0314-pattern-collection-spreads.md)。
