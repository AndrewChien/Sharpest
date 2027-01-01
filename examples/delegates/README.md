# 无捕获委托与 lambda

委托声明、static 方法组、`Func`／`Action` 和无捕获 lambda 可以作为值传递、返回、复制和存入字段／集合。示例组合普通调用、`.Invoke`、回调参数、显式 `ref` 参数和可空委托。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/delegates/Program.sp --profile release
```

成功退出码为 0。当前 Windows x64 委托使用单个 8 字节非空函数指针，不创建委托包装对象；`D?` 使用同宽度的空指针 niche。Sharpest 的 `D?` 是显式可空值，使用 `HasValue`／`Value`，与 C# 的可空委托引用注解不同。

lambda 可使用明确目标或已有自然类型入口；无捕获匿名方法见 [RFC 0200](../../docs/rfcs/0200-anonymous-methods.md)。普通和 `static` 写法可读取局部const的编译期值，仍不能捕获普通局部、参数或 `this`。需要状态时通过普通参数、`in`／`ref`／`out` 显式传入。借用返回须有 [RFC 0149](../../docs/rfcs/0149-delegate-borrowed-results.md) 的显式来源契约；实例方法组、捕获环境、多播及委托相等性仍未开放。完整契约见 [RFC 0140](../../docs/rfcs/0140-noncapturing-delegates.md)，生成代码见 [Rust 对照](../../benchmarks/delegates/README.md)。
