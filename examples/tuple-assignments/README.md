# 元组赋值解构

`Program.sp` 演示已有变量交换、Copy 结果快照与名称、Span 元素交换、嵌套目标、拥有值交换和资源丢弃。成功退出 0。

在根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/tuple-assignments/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/tuple-assignments/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/tuple-assignments/Program.sp --profile release
```

全部目标先选定，右侧求值一次，全部转换结束后再按目标顺序写入。拥有元素只移动一次；拥有赋值解构的表达式结果须丢弃。原有只读、借用和地址有效性要求继续生效，较早写入不能释放后续已保存地址的来源。foreach 元组声明解构见[遍历示例](../tuple-foreach/README.md)；用户／Copy 记录及扩展 Deconstruct 见[解构示例](../deconstruction/README.md)；混合已有目标与新声明及for初始化见[混合解构示例](../mixed-deconstruction/README.md)，foreach 头部仍不能向已有目标赋值。

完整契约与保守别名限制见 [RFC 0125](../../docs/rfcs/0125-tuple-assignment.md)。
