# 命名空间与类型别名

`Aliases.sp` 为全部输入提供命名空间、标量及构造泛型的全局别名。`Program.sp` 另外定义本文件的元组、静态类、只读视图及已有 Sharpest 类型别名；`M::Item` 显式使用命名空间别名。别名绑定已有类型，移动、借用与确定性清理继续适用。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/using-aliases/Program.sp examples/using-aliases/Models.sp examples/using-aliases/Aliases.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/using-aliases/Program.sp examples/using-aliases/Models.sp examples/using-aliases/Aliases.sp --profile release -o artifacts/using-aliases.exe
```

成功时解释结果与原生退出码均为 0。输入顺序可以交换，但仍需显式列出三个文件。同层导入不能为另一条 `using` 的目标提供名称，因此全局 `IntBox` 的目标写为 `Models.Box<int>`。

普通别名只影响自身文件或词法命名空间声明；全局别名对同次编译生效。`::` 左侧必须是命名空间别名，类型别名访问静态成员或嵌套类型使用点号。示例中的 `Option`、UTF-8 `string` 及其工厂使用 Sharpest 已有契约；它们不表示对应 C# 标准库接口。完整规则与边界见 [RFC 0206](../../docs/rfcs/0206-using-aliases.md)。
