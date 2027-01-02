# 数组保序转换

演示 Array.ConvertAll 的类型推断、拥有 class 输出、记录／可空值／嵌套数组输出，以及输入 unmanaged、输出无约束的泛型包装。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-convert-all/Program.sp
~~~

成功输出0。映射共享借用来源，按原下标顺序恰调用一次 Converter，将每项结果转入独立拥有的数组。输入须为非借用Copy，输出不要求Copy或默认值；结果按已知长度一次预留并直接转交缓冲区，不做扩容或第二次复制。完整契约见[RFC 0283](../../docs/rfcs/0283-array-convert-all.md)。
