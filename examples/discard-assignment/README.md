# 丢弃赋值与拥有值清理

`_ = expression` 在没有名为 `_` 的现存符号时执行丢弃赋值。示例验证嵌套实参的求值顺序、已有拥有值的移动与清理、保留普通赋值的目标、元组数组名称转换及借用结果传递。解释和原生运行的退出码均应为 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/discard-assignment/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/discard-assignment/Program.sp --profile release -o artifacts/discard-assignment.exe
~~~

独立 `_ = owned` 会移动拥有值，未转交的结果在完整表达式结束时释放，源随后不可再用。独立 `_ = (target = value)` 或 `_ = ((left,right)=(...))` 沿原赋值语句路径保留目标；结果需要作为值继续使用时仍遵守已有拥有权规则。`_` 参数、局部、字段或属性按普通名称处理；`@_` 和括号中的未声明 `_` 不触发丢弃识别。语义与限制见 [RFC 0225](../../docs/rfcs/0225-discard-assignments.md)。
