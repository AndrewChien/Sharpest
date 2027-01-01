# 静态导入

`Imports.sp` 为全部输入导入 `Demo.Numbers` 的静态成员／嵌套类型，以及 `Demo.Extensions` 的扩展方法。`Program.sp` 另外导入本文件的重载宿主，并在命名空间内导入枚举成员。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/using-static/Program.sp examples/using-static/Helpers.sp examples/using-static/Imports.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/using-static/Program.sp examples/using-static/Helpers.sp examples/using-static/Imports.sp --profile release -o artifacts/using-static.exe
```

解释结果与原生退出码均应为 0。可以交换文件顺序，但仍需显式传入三个文件。`Pick` 从两个宿主合并重载，`Reader` 和 `Status` 是导入的既有嵌套类型，方法组与泛型方法保留原来的签名和绑定规则。

扩展方法通过 `3.Plus(4)` 调用；`using static` 不允许将它改写为裸调用 `Plus(3, 4)`。同层指令不能互相提供目标名称，所以命名空间中的枚举导入写完整目标 `Demo.Numbers.Status`。规则与当前边界见 [RFC 0207](../../docs/rfcs/0207-using-static.md)。
