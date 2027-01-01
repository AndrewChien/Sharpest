# 窄底层枚举

示例使用 sbyte 状态、short 偏移和 ushort 码值，组合数组、借用遍历、可空增减、隐式整数偏移、静态只读视图及枚举关系模式。解释结果和原生退出码均应为 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/small-enums/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/small-enums/Program.sp --profile release -o artifacts/small-enums.exe
~~~

ParseState 为 1 B，Delta／WireCode 为 2 B。WireCode 的 60001 没有命名成员，仍是有效值；IsExtended 用关系模式覆盖完整底层值域。sbyte 的负状态在读取和比较时保留符号。

checked 对运算结果及底层写回范围检查，越界进入 panic 70。数组和聚合不为枚举增加装箱或运行时类型对象。直接 C 导出继续使用既有整数／缓冲区包装函数。

完整语义和常量零减法的结果类型见 [RFC 0210](../../docs/rfcs/0210-small-enum-underlying-types.md)。
