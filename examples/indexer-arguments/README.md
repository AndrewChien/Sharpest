# 多参数与具名用户索引器

用户索引器支持一个或多个按值参数，以及位置／具名实参。示例检查具名索引初始化、复合更新时的源码求值顺序与结果快照、readonly struct 的 init，以及接口与实现使用不同参数名时的泛型调用。解释和原生运行均应退出 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/indexer-arguments/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/indexer-arguments/Program.sp --profile release -o artifacts/indexer-arguments.exe
~~~

读取、简单赋值和初始化可以消费拥有型下标；复合更新、增减和 `??=` 要求下标为 Copy，因为同一组值会传给 getter 与 setter。借用来源、接收者地址和初始化阶段权限继续检查。重载选择及同声明访问器配对见 [RFC 0232](../../docs/rfcs/0232-indexer-overloads.md)；参数默认值、params、引用形参和静态索引器尚未开放。完整规则见 [RFC 0231](../../docs/rfcs/0231-indexer-arguments.md)。
