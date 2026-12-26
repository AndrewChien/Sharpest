# 接口借用返回

`IWindow.Values` 使用 `[BorrowedFrom("this")]` 声明返回视图的寿命受接收者约束。泛型函数在开放模板中依照接口契约检查，具体化后直接绑定 `Window.Values`，没有接口对象或动态分派。实现的实际来源由编译器推断并验证。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/interface-borrows/Program.sp --profile release -o artifacts/interface-borrows.exe
./artifacts/interface-borrows.exe
```

示例在视图最后使用后替换拥有数组，正常退出码为0。在最后使用之前替换数组会违反借用规则。方法返回使用 `[return: BorrowedFrom("source")]`；属性／索引器在声明上使用无目标属性。完整边界见 [RFC 0075](../../docs/rfcs/0075-interface-borrow-contracts.md)。
