# List 集合初始化器

`Program.sp` 演示有容量的集合初始化、元素从左到右各求值一次、目标类型 new、拥有元素和整个集合的移动。成功返回0。

先在仓库根目录完成编译器的 Release 构建，再执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/list-initializers/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/list-initializers/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/list-initializers/Program.sp --profile release
```

`interpret` 打印0，原生程序成功退出码为0。容量2的集合逐项加入3个元素，按既有 Add 规则增长到4；希望预留更多容量时显式传入构造容量。拥有元素消费转交，不能重复放入同一拥有对象，集合正常清理时释放全部有效元素。详见 [RFC 0105](../../docs/rfcs/0105-list-initializers.md)。
