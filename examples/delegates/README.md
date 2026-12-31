# 无捕获委托与 lambda

委托声明、static 方法组、`Func`／`Action` 和无捕获 lambda 可以作为值传递、返回、复制和存入字段／集合。示例组合普通调用、`.Invoke`、回调参数、显式 `ref` 参数和可空委托。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/delegates/Program.sp --profile release
```

成功退出码为 0。当前 Windows x64 委托使用单个 8 字节非空函数指针，不创建委托包装对象；`D?` 使用同宽度的空指针 niche。Sharpest 的 `D?` 是显式可空值，使用 `HasValue`／`Value`，与 C# 的可空委托引用注解不同。

lambda 必须有明确的委托目标类型，普通和 `static` 写法均不得捕获外部局部、参数或 `this`。需要状态时通过普通参数、`in`／`ref`／`out` 显式传入。实例方法组、捕获环境、多播、委托相等性和借用返回尚未开放。完整契约见 [RFC 0140](../../docs/rfcs/0140-noncapturing-delegates.md)，生成代码见 [Rust 对照](../../benchmarks/delegates/README.md)。
