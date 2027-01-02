# 扩展GetEnumerator示例

Numbers只声明Start和Count字段。导入Enumeration命名空间后，foreach通过NumberExtensions.GetEnumerator(this in Numbers)取得值类型枚举器，累加3、4、5、6并打印18；只读接收者保留来源，第二行仍打印Count的4。完整选择和所有权规则见[RFC 0310](../../docs/rfcs/0310-extension-pattern-foreach.md)。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/extension-pattern-foreach/ExtensionPatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/extension-pattern-foreach/ExtensionPatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/extension-pattern-foreach/ExtensionPatternForEach.spproj --profile release
~~~

目标标准输出为两行18、4，正常退出0；interpret另打印入口结果0。扩展入口支持按值或this in，this ref不作为隐式枚举入口。按值传递拥有来源遵守移动规则；本例通过this in保留来源，没有暗中复制拥有值。Current的引用元素规则见[RFC 0309](../../docs/rfcs/0309-reference-current-foreach.md)。借用聚合枚举器见[RFC 0311](../../docs/rfcs/0311-borrowed-pattern-foreach.md)，异步和动态接口值枚举仍未开放。本例不包含运行性能或RSS达标声明。
