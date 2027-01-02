# 借用ref struct枚举器示例

Numbers拥有数组，GetEnumerator返回只保存ReadOnlySpan和索引的NumberEnumerator。foreach通过ref readonly Current读取原数组，打印总和6；整个过程保留Numbers.Values的所有权，循环后修改第一个元素并打印9。无需转交或复制数组，也不为游标建立堆对象。完整权限与范围见[RFC 0311](../../docs/rfcs/0311-borrowed-pattern-foreach.md)。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/borrowed-pattern-foreach/BorrowedPatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/borrowed-pattern-foreach/BorrowedPatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/borrowed-pattern-foreach/BorrowedPatternForEach.spproj --profile release
~~~

目标标准输出为两行6、9，正常退出0；interpret另打印入口结果0。在循环体内修改或覆盖numbers.Values会被拒绝，因为枚举器仍借用来源。计数和索引等普通Copy状态可以修改，ReadOnlySpan及嵌套借用字段须readonly且不能在构造后重新绑定。可写Span字段、ref/in/out聚合句柄、动态接口值与异步仍在边界之外；本例不包含运行性能或RSS达标声明。
