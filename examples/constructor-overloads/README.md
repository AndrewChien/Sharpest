# 多个构造函数

Ticket 的无参数、单个按值参数及 ref／out 参数构造可以共存；具名实参保持源码求值顺序。泛型借用结构 Row 的第二个构造直接借用数组输入，读取结果结束后可以再次修改来源。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/constructor-overloads/Program.sp --profile release
```

成功退出码为0。当前要求实参个数、名称和修饰符能够唯一确定目标；多个候选需要根据类型或转换优先级区分时会报 SHP3060。完整边界见 [RFC 0154](../../docs/rfcs/0154-constructor-overload-shapes.md)。
