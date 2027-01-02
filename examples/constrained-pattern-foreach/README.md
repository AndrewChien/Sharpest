# 接口约束的同步枚举示例

Sum<S,E>只依赖ISource<E>及ICursor约束，通过foreach累加3、4、5、6，打印18并退出0。来源及枚举器都采用值类型，编译时将三个隐式成员绑定到Numbers和NumberEnumerator的实际实现。完整契约见[RFC 0308](../../docs/rfcs/0308-constrained-pattern-foreach.md)，基本模式见[RFC 0307](../../docs/rfcs/0307-pattern-foreach.md)。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/constrained-pattern-foreach/ConstrainedForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/constrained-pattern-foreach/ConstrainedForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/constrained-pattern-foreach/ConstrainedForEach.spproj --profile release
~~~

目标标准输出为一行18，interpret另显示入口结果0。约束不产生动态接口值；引用Current与ref／ref readonly遍历见[RFC 0309](../../docs/rfcs/0309-reference-current-foreach.md)；扩展入口见[RFC 0310](../../docs/rfcs/0310-extension-pattern-foreach.md)；借用聚合枚举器见[RFC 0311](../../docs/rfcs/0311-borrowed-pattern-foreach.md)，异步及struct释放钩子尚未开放。本例仅展示泛型语义，不是运行性能或内存验收结果。
