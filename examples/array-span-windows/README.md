# 数组位置窗口与具名切片

示例用保存的Range借用数组窗口，以具名Slice原地写入，再通过泛型辅助函数用Index返回数组后缀；每个子视图使用结束后，原数组恢复权限。末尾Index和默认Range分别展示尾端空视图与起点空视图，窗口本身不分配结果缓冲区。

从仓库根目录执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/array-span-windows/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- build examples/array-span-windows/Program.sp -o artifacts/array-span-windows.exe --profile release
~~~

正常结果为0。`data.AsSpan(range)`与数组范围复制`data[range]`具有不同资源语义，前者保持来源借用；具名实参始终按源码顺序求值。完整接口、重载选择和权限限制见[RFC 0298](../../docs/rfcs/0298-array-span-windows.md)。
