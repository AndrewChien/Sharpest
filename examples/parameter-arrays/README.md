# params 参数数组

`Program.sp` 展示空展开、普通展开、显式数组和具名数组调用、可选前缀、泛型数值推断、用户委托与自然 lambda、struct 构造和返回参数数组。

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/parameter-arrays/Program.sp
```

成功时打印 0，命令退出码为 0。使用 `run examples/parameter-arrays/Program.sp --profile release` 可生成并执行原生程序。

显式数组按值传入时移动，示例中的 values 在 Sum 调用后不能再次使用。展开元素也遵守已有拥有规则；空展开的打包零分配，普通非空数组沿既有分配及确定性释放路径。调用时能否展开由方法／委托的静态签名决定，Func 不从目标 lambda 继承 params。完整范围与限制见 [RFC 0257](../../docs/rfcs/0257-parameter-arrays.md)。
