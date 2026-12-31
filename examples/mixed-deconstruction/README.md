# 混合解构与 for 初始化声明

`Program.sp` 演示已有目标与显式／var 新声明混用、Copy 记录方法解构、嵌套 designation、拥有输出替换及 for 初始化器。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/mixed-deconstruction/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/mixed-deconstruction/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/mixed-deconstruction/Program.sp --profile release -o artifacts/mixed-deconstruction.exe
./artifacts/mixed-deconstruction.exe
```

先保存全部已有目标位置，再求右侧、调用 Deconstruct 并转换，最后依次写入。新局部在解构后可用，for 初始化的新局部只在该循环中可见。原有同名冲突、确定赋值、移动和地址失效检查继续生效。

拥有输入与输出只移动一次，已有目标的旧值在覆盖时清理，丢弃在完整解构结束时清理。新声明只能用于独立语句或 for 初始化器；foreach 仍只允许新声明／丢弃。完整契约见 [RFC 0130](../../docs/rfcs/0130-mixed-deconstruction.md)，纯赋值结果见[赋值解构示例](../tuple-assignments/README.md)。
