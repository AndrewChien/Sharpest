# 接口 init 与泛型对象初始化

接口实例属性和索引器可以声明 `init;` 或 `get; init;`。示例使用普通 C# 初始化语法，在 `where T : IValue, new()` 下创建 readonly struct，并通过另一个接口初始化重载索引器。解释结果和原生退出码均应为 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/interface-init/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/interface-init/Program.sp --profile release -o artifacts/interface-init.exe
~~~

泛型初始化只访问接口声明的 set/init；实现的额外成员不加入候选。下标具名参数按接口名称绑定，表达式保持源码顺序；本例的 byte 实参仍调用接口要求的 int 索引器，实现额外的 byte 重载不改变选择。

自动属性恢复字段初始化，自定义 init 恢复直接调用，实际无参构造和声明初值继续执行。init 不能代替 set 实现接口，set 也不能代替 init；完成初始化后不能再通过泛型接收者写 init。拥有字段仍须完整初始化，拥有值只移动一次并沿原路径释放。完整规则见 [RFC 0234](../../docs/rfcs/0234-interface-init-initializers.md)。
