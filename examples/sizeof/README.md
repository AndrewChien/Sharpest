# sizeof 与原生布局

示例用枚举常量大小、泛型 RepresentationSize<T>() 和现有目标对齐规则，计算消息头及带标签聚合的字节数，并用于数组和栈缓冲区长度。解释结果与原生退出码均应为 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/sizeof/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/sizeof/Program.sp --profile release -o artifacts/sizeof.exe
~~~

MessageKind 的 sizeof 是安全上下文中的 int 常量，可转换为 byte。Header 的大小为 8 B，Tagged<Header> 因对齐填充为 12 B；泛型 sizeof(T) 需要 unsafe，且即使 T = int 也不是语言常量表达式。查询不会构造 T 或分配其拥有资源。

sizeof(byte[]) 返回 16 B 的数组句柄大小；示例 output 的 24 B 元素负载需要另外按长度计算。空 struct、原生字符串／容器以及可空 niche 等布局可能不同于 CLR。完整契约见 [RFC 0211](../../docs/rfcs/0211-sizeof-and-unsafe-contexts.md)。
