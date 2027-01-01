# 用户索引器重载

同一类型可以按下标类型或数量声明多个索引器。示例用多参数读写索引器和 bool getter 共存，检查具名复合更新的源码求值顺序、结果快照与访问器配对；泛型调用还检查接口和实现的参数名、声明顺序不同。解释和原生运行均应退出 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/indexer-overloads/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/indexer-overloads/Program.sp --profile release -o artifacts/indexer-overloads.exe
~~~

先按下标选中声明，再检查对应访问器；最佳匹配缺少 getter／setter 或没有访问权限时，不回退到其他重载。开放泛型保存已检查的选择，具体化不会因参数类型合流而改选。参数默认值、params、引用形参、静态索引器及接口 init／静态 setter 尚未开放；接口实例写入见 [RFC 0233](../../docs/rfcs/0233-interface-setters.md)。完整契约见 [RFC 0232](../../docs/rfcs/0232-indexer-overloads.md)。
