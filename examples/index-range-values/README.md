# Index／Range 值

示例保存并复用`Index last=^1`和`Range middle=1..^1`：泛型辅助函数按范围返回可写Span，修改结果影响原栈缓冲区；同一范围应用于数组时返回独立拥有副本。GetOffsetAndLength返回Offset／Length，位置值本身不分配堆存储。

从仓库根目录执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/index-range-values/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- build examples/index-range-values/Program.sp -o artifacts/index-range-values.exe --profile release
~~~

参考执行器输出0，生成的原生程序正常退出码为0。Index／Range不保存集合来源，使用结果产生的借用仍受生命周期／权限检查；非法构造或越界沿致命panic契约。支持范围与求值顺序差异见[RFC 0296](../../docs/rfcs/0296-index-range-values.md)。
