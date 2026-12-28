# struct 构造参数

示例覆盖乱序具名构造、可选值、readonly ref struct 借用输入、泛型 default(T) 和零参数默认构造。成功退出码为0。

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/constructor-arguments/Program.sp --profile release
```

显式实参按源码顺序求值，构造按形参位置接收。`new Position()` 使用值类型默认构造，不因带参构造的row默认值而将Row设为7。完整契约见 [RFC 0092](../../docs/rfcs/0092-constructor-arguments.md)。
