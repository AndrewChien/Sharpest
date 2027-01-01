# 静态抽象接口 setter

接口可声明 `static abstract` 的 set-only 和 get/set 计算属性；泛型代码通过 `where C : IThreshold` 进行 `C.Value = input`、Copy 更新或适用的 `??=`。示例组合普通泛型方法和泛型拥有类型中的泛型方法。解释结果和原生退出码均应为 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/static-interface-setters/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/static-interface-setters/Program.sp --profile release -o artifacts/static-interface-setters.exe
~~~

示例的计算 getter 每次返回 3，setter 校验传入值为 7 后修改自己的局部 value；赋值及复合赋值结果仍保留调用前的 7。访问器没有隐式存储，赋值后再次读取仍为 3。静态自动属性和可变静态字段仍在当前语言范围之外。

具体化保持接口选中的访问器，生成直接函数调用。实现须为 public static 用户 setter，拥有参数只转交一次，拥有赋值／合并赋值结果只能丢弃。set-only 属性不能当成方法或方法组，接口名也不能直接调用抽象 setter。完整规则见 [RFC 0235](../../docs/rfcs/0235-static-abstract-interface-setters.md)。
