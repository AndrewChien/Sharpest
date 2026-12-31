# 内建 checked 算术

示例检查 int 加法、byte／char／枚举／可空增减、显式窄化和嵌套 unchecked 回绕。可空空输入跳过底层运算；嵌套上下文由最近的 checked／unchecked 决定。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/checked-arithmetic/Program.sp --profile release
```

成功退出码为 0。将运行时变量的值改到目标范围之外，例如在 checked 块中对 byte 最大值执行 ++，原生程序将沿 panic 协议以 70 退出；常量溢出通常在编译期拒绝。

默认运行时加减乘与取负继续回绕。checked 不动态改变被调用函数的运算语义，用户 operator checked／checked 显式转换声明见 [RFC 0181](../../docs/rfcs/0181-user-checked-operators.md)。当前采用 panic，不提供 CLR OverflowException 和栈展开。完整契约见 [RFC 0180](../../docs/rfcs/0180-checked-arithmetic.md)。
