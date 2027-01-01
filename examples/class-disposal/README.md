# 原生 class 资源释放

Scratch 实现 Sharpest 原生 `System.IDisposable`，拥有一个 int 数组。正常释放时先调用 Dispose 检查完整状态，再由编译器释放数组及对象；用户钩子不需要手动释放字段。using 声明限定 first 到 Main 块结束，using 语句限定 nested 到主体结束，泛型 Release 通过显式 Dispose 提前消费 early；optional?.Dispose() 提前消费可空资源，empty?.Dispose() 消费空值并跳过钩子。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/class-disposal/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/class-disposal/Program.sp --profile release -o artifacts/class-disposal.exe
~~~

解释及原生退出码均应为 0。解释资源检查应观察到四个 Scratch 钩子，顺序为 nested、early、optional、first，每份对象及数组只释放一次。

显式 Dispose 后访问 early 会编译失败；条件释放后 optional 和 empty 也均不能再用，见 [RFC 0238](../../docs/rfcs/0238-conditional-disposal.md)。using 绑定不能重新赋值或取可写 ref，但可修改对象负载；按值移动和显式消费仍按 Sharpest 所有权执行。普通资源拥有者即使不写 using，也会在正常作用域退出时运行同一 drop。panic 不承诺清理，当前不支持 struct 释放钩子、await using 或用户终结器。这些与 .NET 的自动 GC 和可重复 Dispose 有明确差异，见 [RFC 0237](../../docs/rfcs/0237-class-disposal-and-using.md)。
