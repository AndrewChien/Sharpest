# 多个构造函数

Ticket 的无参数、int／bool 按值参数及 ref／out 参数构造可以共存；类型参与候选选择，具名实参保持源码求值顺序。Ranked<int> 的直接构造选择原始 int 形参，而 Make<int> 保持开放泛型模板中已经选定的 T 形参构造。泛型借用结构 Row 的第二个构造直接借用数组输入，读取结果结束后可以再次修改来源。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/constructor-overloads/Program.sp --profile release
```

成功退出码为0。多个构造支持已有类型转换排序；真实歧义及尚未开放的跨目标上下文推断报 SHP3060。基础声明见 [RFC 0154](../../docs/rfcs/0154-constructor-overload-shapes.md)，转换与泛型保持规则见 [RFC 0155](../../docs/rfcs/0155-constructor-overload-conversions.md)。
