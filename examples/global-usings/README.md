# 跨文件全局命名空间导入

`Imports.sp` 中的 `global using Models;` 与 `global using Operations;` 对同次编译的全部文件生效，`Program.sp` 可以直接使用 `Box<T>` 和泛型扩展方法 `Keep()`。普通 `using` 仍只影响所在文件或命名空间声明。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/global-usings/Program.sp examples/global-usings/Imports.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/global-usings/Program.sp examples/global-usings/Imports.sp --profile release -o artifacts/global-usings.exe
```

成功时解释结果与原生退出码均为 0。两个输入文件可以交换顺序；命令行仍需显式列出全部文件，全局导入不自动加载源码或程序集。

全局导入只允许在编译单元中声明，并须位于本文件的普通 `using` 之前。支持源码及当前内建命名空间，也可用 `global::` 指定根命名空间；命名空间／类型别名见 [RFC 0206](../../docs/rfcs/0206-using-aliases.md)，`using static` 和完整 BCL 元数据导入尚未开放。查找优先级、歧义诊断及边界见 [RFC 0205](../../docs/rfcs/0205-global-namespace-imports.md)。
