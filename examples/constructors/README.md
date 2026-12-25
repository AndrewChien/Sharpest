# struct 构造函数与只读成员

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/constructors/Program.sp --profile release -o artifacts/constructors.exe
.\artifacts\constructors.exe
```

示例使用普通 C# 的显式 struct 构造函数、readonly struct、readonly 字段、仅有 get 的自动属性与 readonly 实例方法。RecordPosition 借鉴 CSV 记录的位置信息声明形式；它不是原始 CsvRow 的替代实现，也不包含借用视图字段。

WorkBuffer 拥有数组，构造时安装缓冲区，离开作用域时按已有所有权规则释放。Items 的读取提供只读访问；需要写入时应使用明确的可写字段或方法设计，不能通过只读属性复制出另一个拥有者。

当前每个普通 struct 支持一个显式构造函数，参数按值、按位置传递。类/记录构造函数、构造链、重载、命名/默认构造参数、参数上的 in/ref/out、自动属性初始化器和 set/init 尚未开放。完整契约见 [RFC 0058](../../docs/rfcs/0058-struct-constructors.md)。
