# 用户泛型方法

本例用同一泛型 Swap／Replace 操作唯一拥有 Item，并用 unmanaged 约束的 Reverse 处理 int／byte 视图。类型实参决定原生函数布局，泛型调用不增加包装对象。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/generic-methods/Program.sp --profile release -o artifacts/generic-methods.exe --timings artifacts/generic-methods.json
& artifacts/generic-methods.exe
```

成功返回0。Swap 和 Replace 按值移动拥有资源，正常退出只释放仍持有的值。Reverse 中的 T 具有 unmanaged 约束，允许复制；它分步读写两个元素，沿用现有视图借用规则。不能在无约束模板中假定 T 可以复制。

当前先支持静态泛型方法和无约束／单一 class、struct、unmanaged 约束。泛型类型、接口约束、实例泛型方法、重载和命名调用参数尚未开放。类型推断与模板检查细节见 [RFC 0068](../../docs/rfcs/0068-user-generic-methods.md)。
