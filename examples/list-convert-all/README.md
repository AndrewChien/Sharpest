# List 保序类型转换

示例使用 Converter<short,Leaf> 与 in 泛型方法把整数映射为独立拥有的对象，再通过 converter: lambda 构造含拥有字段的 struct。清空两份输入集合后仍可读取结果；空映射不执行回调，也不分配结果缓冲区。解释结果与原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-convert-all/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-convert-all/Program.sp --profile release -o artifacts/list-convert-all.exe
~~~

ConvertAll 按原序为每个有效输入回调一次，把输出逐项转交到新 List。输入须为 Copy，泛型输入可使用 unmanaged 约束；输出可拥有资源，不要求默认值。结果容量精确等于来源 Count，正常映射不重分配，回调自身的分配另计。空输入也会求值 converter 工厂。

输出类型可显式指定，或从 lambda、静态方法组和已有 Converter 推断。Converter 是非空 Copy 函数指针，Invoke 参数名为 input，与 Func<TInput,TOutput> 不隐式互转。参数求值与遍历期间共享借用保护来源，完成后结果不保留来源借用。当前仍不支持捕获、拥有输入的隐式复制，以及借用视图或嵌套 List 结果元素。完整契约见 [RFC 0221](../../docs/rfcs/0221-list-convert-all.md)。
