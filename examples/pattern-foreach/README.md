# 同步用户枚举模式示例

Numbers通过GetEnumerator()返回值类型NumberEnumerator。foreach反复调用同一枚举器槽的MoveNext()，成功后读取一次Current，累加3、4、5、6并打印18。无需实现IEnumerable或引入class枚举器。具体语义和边界见[RFC 0307](../../docs/rfcs/0307-pattern-foreach.md)。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/pattern-foreach/PatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/pattern-foreach/PatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/pattern-foreach/PatternForEach.spproj --profile release
~~~

目标标准输出为一行18，正常退出0。interpret另打印入口结果行0。本例使用非借用的按值Current；Copy自动属性与用户getter可用，拥有元素须由合法getter创建独立结果。引用Current与ref／ref readonly遍历见[RFC 0309](../../docs/rfcs/0309-reference-current-foreach.md)，接口约束枚举见[RFC 0308](../../docs/rfcs/0308-constrained-pattern-foreach.md)。扩展入口见[RFC 0310](../../docs/rfcs/0310-extension-pattern-foreach.md)，异步及struct释放钩子尚未开放。示例没有性能或内存达标声明。
