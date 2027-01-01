# 标量 List 按值删除

示例从 int 集合中删除首个重复值，检查未命中时集合保持，并从 short 集合中删除最小值；剩余元素顺序和 Capacity 保持。解释结果与原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-remove/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-remove/Program.sp --profile release -o artifacts/list-remove.exe
~~~

Remove(item)／Remove(item: value) 支持已有整数及 bool 元素，命中返回 true，空或未命中返回 false。每次只删除首个匹配值，不新增分配、重分配或缩容。接收者需要可写权限，活跃元素借用仍会阻止删除；实际未命中也不能绕过静态借用规则。

完整相等、有效前缀、求值与所有权契约见 [RFC 0216](../../docs/rfcs/0216-list-scalar-remove.md)。
