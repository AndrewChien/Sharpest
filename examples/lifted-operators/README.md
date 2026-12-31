# 可空标量运算

`Program.sp` 演示可空整数提升、混合宽度、比较、单次求值、Copy 快照、空输入跳过除零、bool? 三值位运算、枚举和条件访问结果组合。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/lifted-operators/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/lifted-operators/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/lifted-operators/Program.sp --profile release
```

提升二元运算始终从左到右求值两侧；左侧 null 不会跳过右侧，与 `??` 和 `?.` 的惰性行为不同。bool? 的 `&`／`|` 支持三值结果，`&&`／`||` 仍不接受 bool?。`byte? + char?` 的结果是 int?；枚举仍只允许现有底层运算。

可空复合赋值与增减另见[可空原位更新](../nullable-updates/README.md)。一般跨可空数值转换及记录／拥有类型相等尚未开放。完整结果、求值与安全契约见 [RFC 0122](../../docs/rfcs/0122-lifted-scalar-operators.md)。
