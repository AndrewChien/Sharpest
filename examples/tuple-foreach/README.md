# foreach 元组解构

`Program.sp` 演示来源只求值一次、显式类型与 ReadOnlySpan、嵌套解构、普通拥有叶借用、IntoIter 消费和拥有字段丢弃。成功退出 0。

在根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/tuple-foreach/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/tuple-foreach/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/tuple-foreach/Program.sp --profile release -o artifacts/tuple-foreach.exe
./artifacts/tuple-foreach.exe
```

普通遍历保留来源，Copy 叶复制，拥有叶只读借用。IntoIter 显式消费来源，拥有叶可转交，class 负载可修改。全部迭代绑定位置只读。消费遍历的丢弃字段在进入循环体前释放；借用遍历的丢弃字段仍由容器拥有。

头部支持新声明、嵌套和丢弃；用户／Copy记录及扩展Deconstruct见[方法解构遍历示例](../deconstruction-foreach/README.md)，须区分原来源借用与方法交出的拥有输出。await／ref 解构foreach及用户枚举器尚未开放。完整语义、作用域和元组名称兼容边界见 [RFC 0126](../../docs/rfcs/0126-tuple-foreach.md)。
