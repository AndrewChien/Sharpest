# 局部标量常量

`Program.sp` 在编译期求出数组长度、末项下标、byte 模式常量和枚举常量，用栈上缓冲区检查结果。成功返回0。局部常量不生成可寻址的运行时变量；`const Kind Kind = Kind.Data` 沿用 C# 的同名枚举解析。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/local-constants/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/local-constants/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/local-constants/Program.sp --profile release
```

当前支持 int、byte、char、bool 和已有枚举的局部 const。声明与模式中的常量运算默认检查溢出，可显式使用 unchecked。允许省略 in 的只读传参，显式 in/ref/out 和 ref 局部需要位置，因此不能对常量使用。完整范围见 [RFC 0106](../../docs/rfcs/0106-local-scalar-constants.md)，类型成员 const 见[成员常量示例](../member-constants/README.md)，非空 UTF-8 string 常量见[字符串常量示例](../string-constants/README.md)。其他引用常量及完整 C# 常量表达式集合仍待实现。
