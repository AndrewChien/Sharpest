# 普通方法可选参数

`Program.sp` 展示普通方法的默认参数、具名跳参、unmanaged 泛型默认值和接口约束默认值。接口声明 `scale=7`、实现声明 `factor=9`；通过泛型接口约束调用使用 7，直接调用具体方法使用 9。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/optional-arguments/Program.sp --profile release
```

成功退出码为 0。默认值在声明环境检查，调用时在编译期补成普通实参。省略的实参不参与泛型推断；默认值本身仍须满足既有类型、所有权和借用规则。完整契约见 [RFC 0091](../../docs/rfcs/0091-optional-user-arguments.md)。
