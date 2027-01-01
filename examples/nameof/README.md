# 编译期名称字符串

`nameof` 在编译期解析源码名称并生成 UTF-8 字符串字面量，可用于局部／成员常量、默认值、字符串组合和已有字符串模式。它不读取操作数，不调用 getter，也不消费或捕获对象。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/nameof/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/nameof/Program.sp --profile release -o artifacts/nameof.exe
```

成功时解释结果与原生退出码均为 0。示例组合成员名称常量、默认参数、未赋值局部、无捕获 lambda 和已移动对象的名称；名称查询不使已移动对象恢复可读。

当前解析源码声明的局部、参数、局部函数、类型／类型参数、字段／属性、方法组和枚举成员，以及已登记的命名空间与现有内建泛型类型拼写。外部 CLR 元数据成员、约束成员名称及属性实参中的 `nameof` 尚未接入。访问权限和同名普通调用规则见 [RFC 0201](../../docs/rfcs/0201-nameof-expressions.md)。
