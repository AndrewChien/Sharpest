# 接口实例 setter

接口可以声明实例 `set;`、`get; set;` 属性和索引器，由自动属性或自定义 setter 实现。示例通过泛型约束更新自动属性和重载索引器，检查具名实参的源码求值顺序、getter／setter 配对、结果快照，以及实现端不同参数名和声明顺序。解释和原生运行均应退出 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/interface-setters/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/interface-setters/Program.sp --profile release -o artifacts/interface-setters.exe
~~~

`ref T` 保留调用者的可写接收者；接口写契约在开放泛型中检查，具体化后自动属性恢复字段写入，自定义 setter 恢复直接调用。实现须有匹配的 public 实例 setter，private/internal setter 和 init 不能代替。拥有值转交仍要求赋值结果整体丢弃；接口 init 和泛型初始化另见 [RFC 0234](../../docs/rfcs/0234-interface-init-initializers.md)，静态抽象 setter 另见 [RFC 0235](../../docs/rfcs/0235-static-abstract-interface-setters.md)，动态接口值尚未开放。完整规则见 [RFC 0233](../../docs/rfcs/0233-interface-setters.md)。
