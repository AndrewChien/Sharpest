# 用户 checked 运算符与显式转换

Counter 声明普通／checked 加法、增量及显式 int 转换，ICounter 提供对应加法契约。示例检查直接加法、普通与可空增量、checked 转换及泛型约束调用。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/user-checked-operators/Program.sp --profile release
```

成功退出码为0。普通加法／增量显式回绕，checked 版本的函数体显式使用内建 checked 检查；声明本身的 checked 不会自动改变函数体的整数上下文。若把运行时输入改到溢出边界并执行 checked 加法，原生程序沿 panic 协议退出70。

checked 声明需要参数类型与结果类型匹配的普通配对；只有普通版本时，checked 上下文可以调用该普通版本。具体化保持开放泛型已选普通／checked 身份。完整语义和所有权边界见 [RFC 0181](../../docs/rfcs/0181-user-checked-operators.md)。
