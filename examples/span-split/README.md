# 调用者范围缓冲区分割

示例把ReadOnlySpan<char>按逗号分割，将位置写入调用者提供的Span<Range>；组合TrimEntries和RemoveEmptyEntries裁剪空白并跳过空项。容量不足时，最后一个范围保留剩余文本，包括其中的后续分隔符。SplitAny的空字符集合使用固定空白分隔。

从仓库根目录执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/span-split/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- build examples/span-split/Program.sp -o artifacts/span-split.exe --profile release
~~~

正常结果为0。分割本身不创建结果堆缓冲区；Range只保存位置，取出`text[fields[i]]`时才借用原文本。此接口当前为字符只读视图，不隐式转换UTF-8拥有string。完整容量、空项、求值顺序与权限边界见[RFC 0297](../../docs/rfcs/0297-span-split-ranges.md)。
