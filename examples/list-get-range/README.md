# 复制 List 的有效范围

演示 List.GetRange 的独立拥有结果、精确容量、具名参数重排、泛型只读输入，以及来源清空后继续使用副本。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/list-get-range/Program.sp
~~~

成功输出0。只复制Count中的合法窗口，结果Count和Capacity等于请求数量；空结果不分配缓冲区。元素须为Copy值，不要求默认值；拥有资源须显式选择转换或克隆策略。共享来源借用保护参数求值和复制，结果不保留来源借用。完整契约见 [RFC 0289](../../docs/rfcs/0289-list-get-range.md)。
