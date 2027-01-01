# 整数 System.Math API

示例使用 System.Math 类型别名，执行 byte 最小值、short 绝对值、符号判断及 int 范围限制。具名实参按书写顺序求值，方法保留普通整数重载的结果类型。范围限制将 gain 显式转为 int，避免整数常量与窄整数混合时的重载歧义。解释结果和原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/integer-math/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/integer-math/Program.sp --profile release -o artifacts/integer-math.exe
~~~

这些方法由编译器内置的 Sharpest 源码实现，不要求向命令额外添加库文件。Min／Max 支持当前 byte／sbyte／short／ushort／int；Abs／Sign 提供 sbyte／short／int 重载，其他已有整数可按正常隐式转换调用。

Abs 的有符号最小值在 unchecked 调用中仍会 panic。接口范围、名称遮蔽、错误语义及尚未支持的 Math 成员见 [RFC 0214](../../docs/rfcs/0214-integer-math.md)。
