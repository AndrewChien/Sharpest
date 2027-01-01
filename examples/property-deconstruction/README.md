# 属性与用户索引器解构目标

示例通过泛型接口 setter 填充两个属性，再把带具名下标的用户索引器与属性一起解构赋值。全部左侧接收者和下标先求值，右侧及转换随后完成，最后依叶顺序调用 setter。getter 不参与写入，setter 对局部 value 的修改也不改变 Copy 赋值结果。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/property-deconstruction/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/property-deconstruction/Program.sp --profile release -o artifacts/property-deconstruction.exe
~~~

解释及原生退出码均应为 0。trace 为 1234，索引器存储 24，First 存储 4，而解构表达式结果仍为 (3, 4)。

拥有值和拥有下标只移动一次，含拥有结果的赋值解构仍须丢弃结果。先替换拥有者再使用其属性、或较早 setter 可能释放后续目标的子对象／缓冲区时拒绝编译；复杂元素别名继续保守处理。init 沿用原有初始化权限。完整契约见 [RFC 0236](../../docs/rfcs/0236-property-deconstruction-targets.md)。
