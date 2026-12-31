# 标量成员常量

`Program.sp` 让静态类型、枚举和只读位置记录共享编译期常量，使用它们声明栈缓冲区、枚举值和位置参数默认值。成功返回0。常量不进入实例字段布局，也不生成静态存储或运行时初始化函数。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/member-constants/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/member-constants/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/member-constants/Program.sp --profile release
```

成员 const 支持已有 int／byte／char／bool／枚举类型，允许前向及跨文件依赖，循环依赖报错。省略访问修饰符时为 private，public／internal 可从其他类型读取；局部变量和参数仍可遮蔽同名成员。普通／静态／泛型 class、struct、readonly struct 和已有 readonly record struct 可声明。非空 UTF-8 string 常量见[字符串常量示例](../string-constants/README.md)；接口／其他引用常量及完整 C# 常量表达式集合仍待实现。详细契约见 [RFC 0107](../../docs/rfcs/0107-scalar-member-constants.md)。
