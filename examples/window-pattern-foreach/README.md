# 借用窗口Current示例

Chunks保存原数组的ReadOnlySpan和两个Copy索引，Current按值返回最多两个元素的切片。外层foreach逐个取得窗口，内层foreach读取窗口内容，依次打印3、7、5；没有为窗口复制元素或创建拥有数组。循环后修改原数组并打印9。借用聚合、可写Span结果及接口契约见[RFC 0312](../../docs/rfcs/0312-borrowed-current-foreach.md)。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/window-pattern-foreach/WindowPatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/window-pattern-foreach/WindowPatternForEach.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/window-pattern-foreach/WindowPatternForEach.spproj --profile release
~~~

目标标准输出为四行3、7、5、9，正常退出0；interpret另打印入口结果0。Current只在MoveNext成功后求值一次。窗口活跃期间不能修改、移动或覆盖其原来源；ReadOnlySpan窗口的元素不能写入。来源仍由data拥有，最后一次相关使用后恢复可写权限。

循环头使用普通var或精确结果类型；按值Current不提供ref／ref readonly头部所需的句柄地址。窗口不能逃出本地拥有数据的寿命；来自有效外部借用输入的窗口则沿普通借用返回规则处理。本例不代表运行性能或内存目标已经完成。
