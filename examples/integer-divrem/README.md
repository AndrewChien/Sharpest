# 整数 Math.DivRem

示例结合 int 的 out 余数、具名元组结果和 short 最小值除以 -1 的窄化回绕。解释结果与原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/integer-divrem/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/integer-divrem/Program.sp --profile release -o artifacts/integer-divrem.exe
~~~

元组形式的形参名为 left／right，out 形式为 a／b／result。商向零截断，非零余数与被除数同号；元组为两个标量的 Copy 内嵌值，不产生元组对象分配。

除零和 int 最小值除以 -1 会 panic；sbyte／short 的元组形式在最小值除以 -1 时回绕，调用方 checked 不改变这一函数语义。完整接口、布局、求值次序与错误契约见 [RFC 0215](../../docs/rfcs/0215-integer-divrem.md)。
