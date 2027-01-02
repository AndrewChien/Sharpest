# 引用Current与自定义ref foreach

Increment<S,E>通过接口约束取得ref int Current，在同一个值类型枚举器上逐项将1、2、3改成11、12、13并打印和36。Current返回数组中实际元素的地址，枚举器不为每个元素建立新拥有者，离开循环时由枚举器统一清理缓冲区。完整模式与只读规则见[RFC 0309](../../docs/rfcs/0309-reference-current-foreach.md)。

示例的GetEnumerator显式将Numbers.Values转交给枚举器，再把来源字段恢复为空数组。因此第二行打印0。这个效果来自示例函数体，不表示foreach自动消费所有用户来源；无需转交数组的借用ref struct枚举器见[RFC 0311](../../docs/rfcs/0311-borrowed-pattern-foreach.md)及[示例](../borrowed-pattern-foreach/README.md)。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/ref-pattern-foreach/RefPatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/ref-pattern-foreach/RefPatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/ref-pattern-foreach/RefPatternForEach.spproj --profile release
~~~

目标标准输出为两行36、0，正常退出0；interpret还会显示入口结果行0。改成ref readonly foreach时只能读取，改成普通foreach时Copy元素是值快照；普通foreach的拥有型引用元素则是只读借用。本例不包含性能或RSS达标声明。
