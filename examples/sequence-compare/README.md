# Span 字典序比较

演示SequenceCompareTo对UTF-8字节视图、整数公共前缀以及IComparable<T>结构体的比较，包含other:具名参数。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/sequence-compare/Program.sp
~~~

成功输出0。首个不同元素决定结果；公共前缀相等时短序列在前。调用方应检查返回值的正负号或零，不能依赖标量结果的绝对大小。判断自身不分配中间集合，用户CompareTo的效果和资源成本仍保留；完整契约见 [RFC 0294](../../docs/rfcs/0294-sequence-compare.md)。
