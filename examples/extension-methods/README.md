# 源码扩展方法

`Program.sp` 演示 this ref 接收者、具名／可选参数、只读借用返回、泛型视图返回和拥有值的显式按值传递。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/extension-methods/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/extension-methods/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/extension-methods/Program.sp --profile release
```

扩展调用绑定为普通静态函数，接收者只求值一次。this in／ref 保留对应借用权限；this T 按值传参会移动拥有值，所以例中的 first 在 Identity 调用后不能继续使用，资源由 moved 接管并在退出时释放。返回的只读引用和视图仍受来源生命周期约束。

查找范围、开放泛型绑定与当前重载边界见 [RFC 0119](../../docs/rfcs/0119-extension-methods.md)。这不表示已经支持完整的 C# 扩展机制或 BCL。
