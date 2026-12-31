# 局部静态函数

显式块内的 `static` 局部函数支持声明前调用、递归、具名参数、方法组转换，以及普通按值／in／ref／out 参数和可证明来源的借用返回。示例组合普通／泛型局部函数转委托、显式 ref 修改、ref 返回，以及局部函数自身类型参数与外层泛型类型参数。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/local-functions/Program.sp --profile release
```

成功退出码为 0。局部函数降低为普通静态函数，不携带环境或分配闭包。外部局部、值参数与 this 不能捕获，需要状态时显式传参；函数内的拥有值转交和借用检查与普通方法相同。

局部泛型函数支持显式类型实参、现有实参推断和约束检查。方法组如Identity<int>可保留显式写法，也可像示例一样由Func<int, int>的形参推断为Identity<int>，见 [RFC 0144](../../docs/rfcs/0144-method-group-inference.md)。普通／泛型局部函数的按值与in参数可声明默认值；示例的Offset使用声明处局部常量，Zero<int>()按约束补入default(T)。默认值在编译期展开，省略值不参与泛型推断，也不减少方法组转换所需的完整形参数量。见 [RFC 0147](../../docs/rfcs/0147-local-function-optional-arguments.md)。当前要求显式 static；属性和局部重载尚未开放，同一块内不同泛型元数也不能声明同名局部函数。switch 分支内请使用显式块。契约见 [RFC 0142](../../docs/rfcs/0142-static-local-functions.md)与 [RFC 0143](../../docs/rfcs/0143-generic-local-functions.md)，代码生成见 [Rust 对照](../../benchmarks/local-functions/README.md)。
